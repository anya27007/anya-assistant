using System.Net;
using System.Text;
using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Runtime;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class CloudRuntimeTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public CloudRuntimeTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    [Fact]
    public void SaveLoadAndClearKeyPersistSettingsSeparatelyFromSecret()
    {
        FakeSecrets secrets = new();
        using HttpClient client = new();
        CloudRuntime cloud = Create(secrets, client);

        CloudSettings initial = cloud.Load();
        Assert.Equal("openai", initial.Provider);
        Assert.Equal(CloudProfiles.OpenAiEndpoint, initial.Endpoint);
        Assert.False(initial.HasKey);

        CloudSettings saved = cloud.Save("openrouter", null, "openai/gpt-4o-mini");
        Assert.Equal("openrouter", saved.Provider);
        Assert.Equal(CloudProfiles.OpenRouterEndpoint, saved.Endpoint);
        Assert.Equal("openai/gpt-4o-mini", saved.Model);
        Assert.False(saved.HasKey);

        cloud.SaveKey("openrouter", null, "  sk-or-secret  ");
        Assert.Equal("sk-or-secret", secrets.Store["AnyaAssistant/openrouter.ai"]);
        Assert.True(cloud.Load().HasKey);

        string cloudJson = File.ReadAllText(Path.Combine(_temp.FullName, "cloud.json"));
        Assert.DoesNotContain("sk-or-secret", cloudJson);
        Assert.Contains("openrouter", cloudJson);

        cloud.ClearKey("openrouter", null);
        Assert.False(secrets.Store.ContainsKey("AnyaAssistant/openrouter.ai"));
        Assert.False(cloud.Load().HasKey);
    }

    [Fact]
    public void ValidationRejectsEmptyModelAndBadKey()
    {
        using HttpClient client = new();
        CloudRuntime cloud = Create(new FakeSecrets(), client);

        Assert.Throws<InvalidOperationException>(() => cloud.Save("openrouter", null, " "));
        Assert.Throws<InvalidOperationException>(() => cloud.Save("openrouter", null, new string('x', 201)));
        Assert.Throws<InvalidOperationException>(() => cloud.SaveKey("openrouter", null, "bad\nkey"));
        Assert.Throws<InvalidOperationException>(() => cloud.SaveKey("openrouter", null, new string('k', 513)));
    }

    [Fact]
    public void ConfigOverridesStoredCloudSettingsAndEnvironmentKeyFallback()
    {
        FakeSecrets secrets = new();
        using HttpClient firstClient = new();
        using HttpClient secondClient = new();
        CloudRuntime baseCloud = Create(secrets, firstClient);
        baseCloud.Save("openai", null, "gpt-4o-mini");

        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Brain:Cloud:Provider"] = "custom",
                ["Brain:Cloud:Endpoint"] = "https://example.org/v1",
                ["Brain:Cloud:Model"] = "local-model"
            })
            .Build();
        CloudRuntime configured = new(_temp.FullName, config, secrets, secondClient);
        CloudSettings settings = configured.Load();
        Assert.Equal("custom", settings.Provider);
        Assert.Equal("https://example.org/v1/chat/completions", settings.Endpoint);
        Assert.Equal("local-model", settings.Model);

        Environment.SetEnvironmentVariable("ANYA_Brain__Cloud__ApiKey", "env-key");
        try
        {
            Assert.True(configured.Load().HasKey);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANYA_Brain__Cloud__ApiKey", null);
        }
    }

    [Fact]
    public async Task CloudUsesSavedProfileAcrossChatsAndDropsItAfterForget()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler);
        var cloud = Create(new FakeSecrets(), http);
        cloud.Save("openrouter", null, "~deepseek/deepseek-flash-latest");
        cloud.SaveKey("openrouter", null, "test-key");
        ChatSession Open() => new(new FileChatSessionStorage(_temp.FullName), cloud.CreateBrain(),
            new ToolRegistry(), new PermissionService(new RiskClassifier()), new AgentOptions(),
            BrainModes.Cloud, cloud.Load().Model, _temp.FullName, false);
        static Task<bool> Deny(string _) => Task.FromResult(false);
        const string question = "Что ты помнишь из моих настроек?";
        using (var first = Open())
        {
            await first.Ask("/name Мира", Deny, default);
            await first.Ask("/memory Люблю астрономию", Deny, default);
        }

        using var session = Open();
        await session.Ask("/chat Другой чат", Deny, default);
        await session.Ask(question, Deny, default);
        using var doc = JsonDocument.Parse(handler.Body);
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        var prompt = messages[0].GetProperty("content").GetString();
        Assert.Contains("Мира", prompt);
        Assert.Contains("Люблю астрономию", prompt);
        Assert.Equal(question, Assert.Single(session.History).Question);

        await session.Ask("/memory Учу испанский", Deny, default);
        await session.Ask(question, Deny, default);
        using var updated = JsonDocument.Parse(handler.Body);
        var current = updated.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
        Assert.Contains("Учу испанский", current);
        Assert.DoesNotContain("Люблю астрономию", current);

        await session.Ask("/forget", Deny, default);
        await session.Ask(question, Deny, default);
        using var cleared = JsonDocument.Parse(handler.Body);
        var empty = cleared.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
        Assert.DoesNotContain("Мира", empty);
        Assert.DoesNotContain("Учу испанский", empty);
    }

    [Fact]
    public async Task CreateBrainSendsOpenRouterHeadersAndAuthorization()
    {
        FakeSecrets secrets = new();
        CapturingHandler handler = new();
        using HttpClient http = new(handler);
        CloudRuntime cloud = Create(secrets, http);
        cloud.Save("openrouter", null, "openai/gpt-4o-mini");
        cloud.SaveKey("openrouter", null, "sk-or-test");

        IBrain brain = cloud.CreateBrain();
        BrainResponse response = await brain.ProcessAsync(new BrainRequest { Message = "привет" });

        Assert.Equal("ответ", response.Text);
        Assert.Equal("Bearer", handler.Authorization?.Scheme);
        Assert.Equal("sk-or-test", handler.Authorization?.Parameter);
        Assert.Equal("Anya Assistant", handler.Title);
        Assert.Equal("https://openrouter.ai/api/v1/chat/completions", handler.Uri);
        Assert.Contains("openai/gpt-4o-mini", handler.Body);
        Assert.Equal("application/json", handler.ContentType);
    }

    [Fact]
    public void CreateBrainRequiresKeyAndModel()
    {
        using HttpClient client = new();
        CloudRuntime cloud = Create(new FakeSecrets(), client);
        Assert.Throws<InvalidOperationException>(() => cloud.CreateBrain());

        cloud.Save("openai", null, "gpt-4o-mini");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => cloud.CreateBrain());
        Assert.Contains("Ключ API не найден", error.Message);
    }

    private CloudRuntime Create(FakeSecrets secrets, HttpClient client) =>
        new(_temp.FullName, new ConfigurationBuilder().Build(), secrets, client);

    private sealed class FakeSecrets : ISecretStore
    {
        public Dictionary<string, string> Store { get; } = new(StringComparer.Ordinal);

        public string? Read(string target) => Store.TryGetValue(target, out string? value) ? value : null;

        public void Write(string target, string value) => Store[target] = value;

        public void Delete(string target) => Store.Remove(target);
    }

    [Fact]
    public async Task OpenRouterUnauthorizedExplainsKeyTypeWithoutExposingSecrets()
    {
        var handler = new CapturingHandler(HttpStatusCode.Unauthorized);
        using var http = new HttpClient(handler);
        var cloud = Create(new FakeSecrets(), http);
        cloud.Save("openrouter", null, "~deepseek/deepseek-flash-latest");
        cloud.SaveKey("openrouter", null, "sk-or-private");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            cloud.CreateBrain().ProcessAsync(new BrainRequest { Message = "привет" }));
        var message = SessionErrors.Error(error);
        Assert.Contains("HTTP 401", message);
        Assert.Contains("Management Keys", message);
        Assert.DoesNotContain("sk-or-private", message);
        Assert.Contains("~deepseek/deepseek-flash-latest", handler.Body);
    }

    [Fact]
    public void HttpFailureIsDistinctFromNetworkFailure()
    {
        var error = new HttpRequestException("private", null, HttpStatusCode.PaymentRequired);
        Assert.Contains("HTTP 402", SessionErrors.Error(error));
        Assert.DoesNotContain("private", SessionErrors.Error(error));
        Assert.Contains("Нет связи", SessionErrors.Error(new HttpRequestException()));
    }

    private sealed class CapturingHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public System.Net.Http.Headers.AuthenticationHeaderValue? Authorization { get; private set; }
        public string? Title { get; private set; }
        public string? Uri { get; private set; }
        public string Body { get; private set; } = string.Empty;
        public string? ContentType { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Authorization = request.Headers.Authorization;
            Title = request.Headers.TryGetValues("X-Title", out IEnumerable<string>? values) ? values.FirstOrDefault() : null;
            Uri = request.RequestUri?.AbsoluteUri;
            ContentType = request.Content?.Headers.ContentType?.MediaType;
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(token);
            string body = """{"choices":[{"message":{"content":"{\"text\":\"ответ\",\"toolCalls\":[]}"}}]}""";
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }
    }
}
