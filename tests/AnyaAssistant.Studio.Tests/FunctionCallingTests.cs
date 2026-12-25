// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.Cloud;
using AnyaAssistant.Runtime;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class FunctionCallingTests
{
    [Fact]
    public async Task CloudDoesNotExecuteFunctionCallsEmbeddedInOrdinaryText()
    {
        const string text = """{"toolCalls":[{"toolName":"sample.echo","arguments":"{}"}]}""";
        var body = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = text } } } });
        using var http = new HttpClient(new ModelHandler(true, body));
        var brain = new CloudOpenAiCompatibleBrain(http, new Uri("https://example.org/"), "test", "test");
        var response = await brain.ProcessAsync(new BrainRequest
        {
            Message = "Покажи пример вызова",
            AvailableTools = [new ToolDefinition { Name = "sample.echo" }]
        });
        Assert.Empty(response.ToolCalls);
        Assert.Equal(text, response.Text);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task OrdinaryMessageUsesToolsWithPermissionAndReturnsResult(bool cloud, bool approve)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var handler = new ModelHandler(cloud);
            using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.org/") };
            var brain = new CloudOpenAiCompatibleBrain(http, http.BaseAddress, "test", "test");
            var registry = new ToolRegistry();
            var tool = new SampleTool();
            registry.Register(tool);
            using var session = new ChatSession(new FileChatSessionStorage(folder.FullName), brain, registry,
                new PermissionService(new RiskClassifier()), new AgentOptions { MaxIterations = 2 },
                cloud ? BrainModes.Cloud : BrainModes.Local, "test", folder.FullName, false,
                localChatClient: cloud ? null : http);
            var confirmations = 0;
            var deltas = new List<string>();
            var reply = await session.Ask("выполни пример", _ =>
            {
                confirmations++;
                return Task.FromResult(approve);
            }, default, chunk => { deltas.Add(chunk); return Task.CompletedTask; }, autoOpen: true);

            Assert.Equal(1, confirmations);
            Assert.Equal(approve ? 1 : 0, tool.Executions);
            Assert.Equal("Готово", reply.Text);
            Assert.Single(session.History);
            if (!cloud) Assert.Equal(new[] { "Го", "тово" }, deltas);
            Assert.Equal(2, handler.Requests.Count);
            Assert.False(handler.Requests[1].TryGetProperty("tools", out _));
            var definition = handler.Requests[0].GetProperty("tools")[0].GetProperty("function");
            Assert.Equal(cloud ? "sample_echo" : "sample.echo", definition.GetProperty("name").GetString());
            Assert.Equal("object", definition.GetProperty("parameters").GetProperty("type").GetString());
            var messages = handler.Requests[1].GetProperty("messages");
            var assistant = messages[2].GetProperty("tool_calls")[0];
            var result = messages[3];
            Assert.Equal("tool", result.GetProperty("role").GetString());
            Assert.Contains(approve ? "Executed: ok" : "Denied", result.GetProperty("content").GetString());
            if (cloud)
            {
                Assert.Equal("call_42", assistant.GetProperty("id").GetString());
                Assert.Equal("call_42", result.GetProperty("tool_call_id").GetString());
            }
        }
        finally { folder.Delete(true); }
    }

    private sealed class SampleTool : ITool
    {
        public int Executions { get; private set; }
        public string Name => "sample.echo";
        public string Description => "Тест";
        public RiskLevel RiskLevel => RiskLevel.Dangerous;
        public string ParametersJsonSchema => """{"type":"object","properties":{}}""";
        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        {
            Executions++;
            return Task.FromResult("ok");
        }
    }

    private sealed class ModelHandler(bool cloud, string? response = null) : HttpMessageHandler
    {
        public List<JsonElement> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add(JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(token)));
            var body = (cloud, Requests.Count) switch
            {
                (true, 1) => """{"choices":[{"message":{"content":null,"tool_calls":[{"id":"call_42","type":"function","function":{"name":"sample_echo","arguments":"{}"}}]}}]}""",
                (true, _) => """{"choices":[{"message":{"content":"Готово"}}]}""",
                (false, 1) => """{"message":{"tool_calls":[{"function":{"name":"sample.echo","arguments":{}}}]},"done":true}""",
                _ => """
                    {"message":{"content":"Го"},"done":false}
                    {"message":{"content":"тово"},"done":true}
                    """
            };
            return new HttpResponseMessage { Content = new StringContent(response ?? body) };
        }
    }
}
