// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using Xunit;

namespace AnyaAssistant.Application.Tests;

public sealed class ChatSessionSecurityTests
{
    [Theory]
    [InlineData(ToolNames.ReadFile, ToolNames.WebSearch)]
    [InlineData(ToolNames.ReadFile, ToolNames.WebFetch)]
    [InlineData(ToolNames.SearchFiles, ToolNames.WebSearch)]
    [InlineData(ToolNames.SearchFiles, ToolNames.WebFetch)]
    public async Task SuccessfulLocalReadRequiresConfirmationAcrossMessages(string localName, string webName)
    {
        var local = new RecordingTool(localName, RiskLevel.Safe);
        var web = new RecordingTool(webName, RiskLevel.Moderate);
        using var session = Open(local, web);
        var prompts = new List<string>();
        Task<bool> Reject(string prompt)
        {
            prompts.Add(prompt);
            return Task.FromResult(false);
        }

        // Чистая сессия сохраняет штатное поведение Moderate.
        Assert.Equal("Executed", Assert.Single((await session.Ask(webName, Reject, default)).ToolCalls!).Status);
        Assert.Empty(prompts);
        Assert.Equal(1, web.ExecutionCount);

        Assert.Equal("Executed", Assert.Single((await session.Ask(localName, Reject, default)).ToolCalls!).Status);
        Assert.Empty(prompts);

        Assert.Equal("Denied", Assert.Single((await session.Ask(webName, Reject, default)).ToolCalls!).Status);
        Assert.Equal(1, web.ExecutionCount);
        Assert.Contains("локальные файлы", Assert.Single(prompts));

        // Подтверждение относится к конкретному вызову, а не к остальной сессии.
        Assert.Equal("Executed", Assert.Single((await session.Ask(webName, _ => Task.FromResult(true), default)).ToolCalls!).Status);
        Assert.Equal(2, web.ExecutionCount);
        Assert.Equal("Denied", Assert.Single((await session.Ask(webName, Reject, default)).ToolCalls!).Status);
        Assert.Equal(2, web.ExecutionCount);
        Assert.Equal(2, prompts.Count);

        // Новая сессия не наследует состояние предыдущей.
        using var fresh = Open(local, web);
        Assert.Equal("Executed", Assert.Single((await fresh.Ask(webName, Reject, default)).ToolCalls!).Status);
        Assert.Equal(3, web.ExecutionCount);
        Assert.Equal(2, prompts.Count);
    }

    [Fact]
    public async Task FailedReadDoesNotMarkSession()
    {
        var local = new RecordingTool(ToolNames.ReadFile, RiskLevel.Safe, fail: true);
        var web = new RecordingTool(ToolNames.WebSearch, RiskLevel.Moderate);
        using var session = Open(local, web);
        var prompts = new List<string>();
        Task<bool> Reject(string prompt)
        {
            prompts.Add(prompt);
            return Task.FromResult(false);
        }
        Assert.Equal("Failed", Assert.Single((await session.Ask(local.Name, Reject, default)).ToolCalls!).Status);
        Assert.Equal("Executed", Assert.Single((await session.Ask(web.Name, Reject, default)).ToolCalls!).Status);
        Assert.Empty(prompts);
        Assert.Equal(1, web.ExecutionCount);
    }

    private static ChatSession Open(params ITool[] tools)
    {
        var registry = new ToolRegistry();
        foreach (var tool in tools)
            registry.Register(tool);
        return new ChatSession(new TestStorage(), new ToolBrain(), registry,
            new PermissionService(new RiskClassifier()), new AgentOptions(),
            BrainModes.CommandOnly, "", Path.GetTempPath(), false);
    }

    private sealed class ToolBrain : IBrain
    {
        public Task<BrainResponse> ProcessAsync(BrainRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(request.PreviousToolCalls.Count == 0
                ? new BrainResponse { ToolCalls = [new ToolCallRequest { ToolName = request.Message, Arguments = "{}" }] }
                : new BrainResponse { Text = "done" });
    }

    private sealed class RecordingTool(string name, RiskLevel risk, bool fail = false) : ITool
    {
        public string Name => name;
        public string Description => name;
        public RiskLevel RiskLevel => risk;
        public string ParametersJsonSchema => """{"type":"object"}""";
        public int ExecutionCount { get; private set; }

        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        {
            ExecutionCount++;
            return fail ? Task.FromException<string>(new InvalidOperationException("read failed")) : Task.FromResult("[]");
        }
    }

    private sealed class TestStorage : IChatSessionStorage, IConversationStore
    {
        private Profile _profile = new();
        public Profile LoadProfile() => _profile;
        public void SaveProfile(Profile profile) => _profile = profile;
        public string[] ChatNames() => [_profile.Chat];
        public IConversationStore GetStore(string chat, bool persist) => this;
        public IReadOnlyList<Turn> Recent() => [];
        public void Save(string question, string answer) { }
        public void Audit(string tool, string status) { }
    }
}
