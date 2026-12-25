// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using Xunit;

namespace AnyaAssistant.Application.Tests.Chat;

public sealed class ChatSessionTests
{
    [Theory]
    [InlineData("system.open_app", true, true)]
    [InlineData("web.open", true, true)]
    [InlineData("system.open_app", false, false)]
    [InlineData("web.find_site", true, false)]
    [InlineData("web.open", true, false, RiskLevel.Critical)]
    public async Task AutoOpenAppliesToModelAndRegisteredOpenTools(string name, bool enabled, bool executed,
        RiskLevel risk = RiskLevel.Dangerous)
    {
        var registry = new ToolRegistry();
        registry.Register(new EchoTool(name, risk));
        var proposal = new BrainResponse { ToolCalls = [new ToolCallRequest { ToolName = name }] };
        var settings = new TestCommands(new FakeBrain(proposal));
        using var session = new ChatSession(new FakeStorage(), new FakeBrain(proposal), registry,
            new PermissionService(new RiskClassifier()), new AgentOptions(), "Cloud", "", "/workspace", false,
            commands: settings);
        var plain = await session.Ask("открой приложение", Deny, default, autoOpen: enabled);
        Assert.Contains(executed ? "Executed" : "Denied", Assert.Single(plain.Actions));
        var reply = await session.Ask("моя команда", Deny, default, autoOpen: enabled);
        Assert.Contains(executed ? "Executed" : "Denied", Assert.Single(reply.Actions));
    }

    [Fact]
    public async Task UnlimitedIterationsOnlyAppliesToCurrentRequest()
    {
        var step = new BrainResponse { ToolCalls = [new ToolCallRequest { ToolName = "sample.echo" }] };
        var brain = new FakeBrain([.. Enumerable.Repeat(step, 40), new BrainResponse { Text = "Готово" },
            .. Enumerable.Repeat(step, AgentOptions.DefaultMaxIterations)]);
        using var session = Create(new FakeStorage(), brain);

        var reply = await session.Ask("длинная цепочка", Deny, default, unlimitedIterations: true);
        Assert.Equal(40, reply.Actions.Length);
        Assert.Equal("Готово", reply.Text);
        Assert.False(brain.LastRequest!.FinalAnswerOnly);

        var limited = await session.Ask("обычная цепочка", Deny, default);
        Assert.Contains("лимит итераций", limited.Text);
        Assert.True(brain.LastRequest.FinalAnswerOnly);
    }

    private sealed class TestCommands(IBrain brain) : ICommandSettings
    {
        public IBrain? Resolve(string phrase) => phrase == "моя команда" ? brain : null;
        public IReadOnlyList<CommandBinding> List() => [];
        public IReadOnlyList<ToolDefinition> GetTools() => [];
        public void Add(string phrase, string[] actions) => throw new NotSupportedException();
        public void AddAlias(string phrase, string newPhrase) => throw new NotSupportedException();
        public void Save(string? originalPhrase, string phrase, CommandAction[] actions, string[]? aliases = null) =>
            throw new NotSupportedException();
        public void Remove(string phrase) => throw new NotSupportedException();
    }

    [Fact]
    public async Task CommandsAndHistoryUseSingleCoreStorage()
    {
        FakeStorage storage = new();
        using ChatSession session = Create(storage);

        await session.Ask("/name Аня", Deny, default);
        await session.Ask("/memory Кратко", Deny, default);
        await session.Ask("/chat Учёба", Deny, default);

        Assert.Equal(new Profile("Аня", "Кратко", "Учёба"), storage.Profile);
        Assert.True(storage.Saved);

        Reply greeting = await session.Ask("привет", Deny, default);
        Assert.Contains("Аня", greeting.Text);
        Assert.Equal("Учёба", session.User.Chat);
        Assert.Contains(storage.StoreRequests, request => request == ("Учёба", true));
        Assert.Equal("привет", session.History.Single().Question);

        Reply status = await session.Ask("/status", Deny, default);
        Assert.Contains("CommandOnly", status.Text);
        Assert.Contains("/workspace", status.Text);

        Reply tools = await session.Ask("/tools", Deny, default);
        Assert.Contains("sample.echo", tools.Text);

        Reply forget = await session.Ask("/forget", Deny, default);
        Assert.Equal("", session.User.Name);
        Assert.Equal("Учёба", session.User.Chat);
    }

    [Fact]
    public async Task DefaultChatStaysInMemoryUnlessHistorySavingIsEnabledOrChatNamed()
    {
        FakeStorage memoryStorage = new();
        using ChatSession memory = Create(memoryStorage, saveHistory: false);
        await memory.Ask("привет", Deny, default);
        Assert.Contains(memoryStorage.StoreRequests, request => request == (ChatSession.DefaultChat, false));

        FakeStorage savedStorage = new();
        using ChatSession saved = Create(savedStorage, saveHistory: true);
        await saved.Ask("привет", Deny, default);
        Assert.Contains(savedStorage.StoreRequests, request => request == (ChatSession.DefaultChat, true));
    }

    [Fact]
    public async Task ConfiguredInitialChatOverridesProfileWithoutSavingIt()
    {
        FakeStorage storage = new();
        using ChatSession session = Create(storage, initialChat: "first");

        Assert.Equal("first", session.User.Chat);
        Assert.False(storage.Saved);

        await session.Ask("привет", Deny, default);
        Assert.Contains(storage.StoreRequests, request => request == ("first", true));
        Assert.False(storage.Saved);
    }

    [Fact]
    public async Task UnknownSlashCommandReturnsHintWithoutCallingBrain()
    {
        FakeStorage storage = new();
        FakeBrain brain = new();
        using ChatSession session = Create(storage, brain: brain);

        Reply reply = await session.Ask("/unknown", Deny, default);

        Assert.Contains("Неизвестная команда", reply.Text);
        Assert.Contains("/help", reply.Text);
        Assert.Null(brain.LastRequest);
    }

    [Fact]
    public async Task AgentPrefixStripsCommandAndReturnsToolActivities()
    {
        FakeStorage storage = new();
        FakeBrain brain = new(new BrainResponse { Text = "Готово" });
        using ChatSession session = Create(storage, brain: brain);

        Reply reply = await session.Ask("/agent сделай", Deny, default);

        Assert.Equal("Готово", reply.Text);
        Assert.NotNull(brain.LastRequest);
        Assert.Equal("сделай", brain.LastRequest.Message.Trim());
        Assert.Empty(reply.ToolCalls ?? []);
    }

    [Fact]
    public async Task CloudUseSwitchesBrainAndClearKeyCallsRuntime()
    {
        FakeStorage storage = new();
        FakeCloud cloud = new()
        {
            Settings = new CloudSettings("openrouter", CloudProfiles.OpenRouterEndpoint, "", false)
        };
        FakeBrain created = new(new BrainResponse { Text = "Готово" });
        cloud.Brain = created;
        using ChatSession session = Create(storage, cloud: cloud);

        Reply use = await session.Ask("/cloud use openrouter openai/gpt-4o-mini", Deny, default);
        Assert.Contains("openrouter", use.Text);
        Assert.Contains("openai/gpt-4o-mini", use.Text);
        Assert.Equal("openrouter", cloud.SavedProvider);
        Assert.Equal("openai/gpt-4o-mini", cloud.SavedModel);
        Assert.Equal("Cloud", session.Mode);
        Assert.Equal("openai/gpt-4o-mini", session.Model);

        Reply answer = await session.Ask("/agent привет", Deny, default);
        Assert.Equal("Готово", answer.Text);
        Assert.NotNull(created.LastRequest);

        Reply clear = await session.Ask("/cloud clear-key", Deny, default);
        Assert.Contains("удалён", clear.Text);
        Assert.Equal(1, cloud.ClearCalls);

        Reply status = await session.Ask("/cloud", Deny, default);
        Assert.Contains(CloudProfiles.OpenRouterEndpoint, status.Text);
        Assert.Contains("Ключ API", status.Text);
    }

    [Fact]
    public async Task ConfigureCloudStoresKeyWithoutEchoingIt()
    {
        FakeStorage storage = new();
        FakeCloud cloud = new()
        {
            Settings = new CloudSettings("openrouter", CloudProfiles.OpenRouterEndpoint, "openai/gpt-4o-mini", false)
        };
        cloud.Brain = new FakeBrain(new BrainResponse { Text = "ок" });
        using ChatSession session = Create(storage, cloud: cloud);

        Reply reply = session.ConfigureCloud("openrouter", null, "openai/gpt-4o-mini", "sk-secret-123");

        Assert.DoesNotContain("sk-secret-123", reply.Text);
        Assert.Contains("Облако: openrouter", reply.Text);
        Assert.Contains("Ключ API: сохранён", reply.Text);
        Assert.Equal("sk-secret-123", cloud.SavedKey);
        Assert.Equal("Cloud", session.Mode);
        Assert.Equal("openai/gpt-4o-mini", session.Model);
    }

    [Fact]
    public async Task ConfigureModeSwitchesBrainAndModelAndReportsErrors()
    {
        FakeStorage storage = new();
        FakeBrainRuntime runtime = new();
        using ChatSession session = Create(storage, brainRuntime: runtime);

        Reply local = await session.Ask("/mode local", Deny, default);
        Assert.Contains("Local", local.Text);
        Assert.Equal("Local", session.Mode);
        Assert.Equal("Local-model", session.Model);
        Assert.Equal("Local", runtime.LastMode);

        Reply cloud = session.ConfigureMode("cloud");
        Assert.Contains("Cloud", cloud.Text);
        Assert.Equal("Cloud", session.Mode);
        Assert.Equal("Cloud-model", session.Model);
        Assert.Equal("Cloud", runtime.LastMode);

        Reply invalid = session.ConfigureMode("unknown");
        Assert.Contains("Неизвестный режим", invalid.Text);
        Assert.Equal("Cloud", session.Mode);

        Reply status = await session.Ask("/mode", Deny, default);
        Assert.Contains("CommandOnly", status.Text);
        Assert.Contains("Cloud", status.Text);
    }

    [Fact]
    public async Task ConfigCommandSetsCloudModelAndEndpoint()
    {
        FakeStorage storage = new();
        FakeCloud cloud = new()
        {
            Settings = new CloudSettings("openrouter", CloudProfiles.OpenRouterEndpoint, "old-model", false)
        };
        using ChatSession session = Create(storage, cloud: cloud);

        Reply setModel = await session.Ask("/config set Brain:Cloud:Model new-model", Deny, default);
        Assert.Contains("new-model", setModel.Text);
        Assert.Equal("openrouter", cloud.SavedProvider);
        Assert.Equal("new-model", cloud.SavedModel);

        cloud.Settings = cloud.Settings with { Model = "new-model" };
        Reply setEndpoint = await session.Ask(
            "/config set Brain:Cloud:Endpoint https://other.example/v1", Deny, default);
        Assert.Contains("https://other.example/v1", setEndpoint.Text);
        Assert.Equal("new-model", cloud.SavedModel);

        Reply show = await session.Ask("/config", Deny, default);
        Assert.Contains("openrouter", show.Text);
        Assert.Contains("Ключ API", show.Text);
    }

    [Fact]
    public async Task SetKeyCommandsStoreKeyWithoutEchoingOrHistory()
    {
        FakeStorage storage = new();
        FakeCloud cloud = new()
        {
            Settings = new CloudSettings("openrouter", CloudProfiles.OpenRouterEndpoint, "model-a", false)
        };
        using ChatSession session = Create(storage, cloud: cloud);

        Reply cloudReply = await session.Ask("/cloud set-key sk-secret-111", Deny, default);
        Assert.Equal("sk-secret-111", cloud.SavedKey);
        Assert.DoesNotContain("sk-secret-111", cloudReply.Text);
        Assert.Contains("Ключ API сохранён", cloudReply.Text);

        Reply configReply = await session.Ask("/config set-key sk-secret-222", Deny, default);
        Assert.Equal("sk-secret-222", cloud.SavedKey);
        Assert.DoesNotContain("sk-secret-222", configReply.Text);

        Reply settingReply = await session.Ask(
            "/config set Brain:Cloud:ApiKey sk-secret-333", Deny, default);
        Assert.Equal("sk-secret-333", cloud.SavedKey);
        Assert.DoesNotContain("sk-secret-333", settingReply.Text);
        Assert.Empty(session.History);
    }

    [Fact]
    public async Task CloudCommandsExplainMissingRuntime()
    {
        FakeStorage storage = new();
        using ChatSession session = Create(storage);

        Reply reply = await session.Ask("/cloud", Deny, default);

        Assert.Contains("недоступен", reply.Text);
    }

    [Theory]
    [InlineData("/cloud clear-key")]
    [InlineData("/cloud use openrouter other")]
    [InlineData("/config cloud openrouter other")]
    public async Task CloudChangeCannotReusePreviousClient(string command)
    {
        FakeBrain previous = new();
        FakeCloud cloud = new() { Brain = previous };
        using ChatSession session = Create(new FakeStorage(), cloud: cloud);
        session.ConfigureCloud("openai", null, "model", "first-key");
        Assert.Equal("Cloud", session.Mode);
        cloud.FailCreation = true;

        await session.Ask(command, Deny, default);
        await session.Ask("/agent test", Deny, default);
        Assert.Null(previous.LastRequest);

        FakeBrain next = new();
        cloud.FailCreation = false;
        cloud.Brain = next;
        session.ConfigureCloud("openrouter", null, "other", "second-key");
        await session.Ask("/agent retry", Deny, default);
        Assert.NotNull(next.LastRequest);
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("bad\nmodel")]
    public void InvalidModelLeavesKeyAndProfileUntouched(string model)
    {
        FakeCloud cloud = new();
        using ChatSession session = Create(new FakeStorage(), cloud: cloud);
        session.ConfigureCloud("openai", null, model, "replacement");
        Assert.Null(cloud.SavedKey);
        Assert.Null(cloud.SavedModel);
    }

    [Fact]
    public async Task CommandPreservesUrlAfterAddressingAssistant()
    {
        FakeBrain brain = new();
        using ChatSession session = Create(new FakeStorage(), brain: brain);
        await session.Ask("Аня, Открой https://example.org/Docs/AbC?q=XY", Deny, default);
        Assert.EndsWith("https://example.org/Docs/AbC?q=XY", brain.LastRequest!.Message.Trim());
    }

    private sealed class FakeCloud : ICloudRuntime
    {
        public CloudSettings Settings { get; set; } = new("openai", CloudProfiles.OpenAiEndpoint, "gpt-4o-mini", false);
        public IBrain Brain { get; set; } = new FakeBrain();
        public string? SavedProvider { get; private set; }
        public string? SavedModel { get; private set; }
        public string? SavedKey { get; private set; }
        public int ClearCalls { get; private set; }

        public CloudSettings Load() => Settings;

        public CloudSettings Save(string provider, string? endpoint, string model)
        {
            SavedProvider = provider;
            SavedModel = model;
            Settings = new CloudSettings(
                provider,
                endpoint ?? CloudProfiles.DefaultEndpoint(provider),
                model,
                Settings.HasKey);
            return Settings;
        }

        public void SaveKey(string provider, string? endpoint, string apiKey)
        {
            SavedKey = apiKey;
            Settings = Settings with { HasKey = true };
        }

        public void ClearKey(string provider, string? endpoint)
        {
            ClearCalls++;
            Settings = Settings with { HasKey = false };
        }

        public bool FailCreation { get; set; }
        public IBrain CreateBrain() => FailCreation ? throw new InvalidOperationException("Нет ключа") : Brain;
    }

    private static ChatSession Create(
        FakeStorage storage,
        FakeBrain? brain = null,
        bool saveHistory = false,
        string? initialChat = null,
        FakeCloud? cloud = null,
        FakeBrainRuntime? brainRuntime = null)
    {
        ToolRegistry registry = new();
        registry.Register(new EchoTool());

        return new ChatSession(
            storage,
            brain ?? new FakeBrain(),
            registry,
            new PermissionService(new RiskClassifier()),
            new AgentOptions(),
            "CommandOnly",
            "",
            "/workspace",
            saveHistory,
            initialChat: initialChat,
            cloudRuntime: cloud,
            brainRuntime: brainRuntime);
    }

    private sealed class FakeBrainRuntime : IBrainRuntime
    {
        public IReadOnlyList<string> AvailableModes => BrainModes.All;
        public string? LastMode { get; private set; }

        public IBrain CreateBrain(string mode)
        {
            LastMode = BrainModes.Normalize(mode);
            return new FakeBrain();
        }

        public string ModelFor(string mode) => BrainModes.Normalize(mode) + "-model";

        public HttpClient? CreateLocalChatClient() => null;
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);

    private sealed class FakeStorage : IChatSessionStorage
    {
        private readonly Dictionary<string, InMemoryStore> _stores = new(StringComparer.Ordinal);

        public Profile Profile { get; private set; } = new();
        public bool Saved { get; private set; }
        public List<(string Chat, bool Persist)> StoreRequests { get; } = [];

        public Profile LoadProfile() => Profile;

        public void SaveProfile(Profile profile)
        {
            Profile = profile;
            Saved = true;
        }

        public string[] ChatNames() => _stores.Keys.Where(name => name != ChatSession.DefaultChat).Order().ToArray();

        public IConversationStore GetStore(string chat, bool persist)
        {
            StoreRequests.Add((chat, persist));
            if (!_stores.TryGetValue(chat, out InMemoryStore? store))
            {
                store = new InMemoryStore();
                _stores[chat] = store;
            }

            return store;
        }
    }

    private sealed class InMemoryStore : IConversationStore
    {
        private readonly List<Turn> _turns = [];

        public IReadOnlyList<Turn> Recent() => _turns.ToArray();

        public void Save(string question, string answer)
        {
            _turns.Add(new Turn(question, answer));
            if (_turns.Count > 8) _turns.RemoveAt(0);
        }

        public void Audit(string tool, string status)
        {
        }
    }

    private sealed class FakeBrain(params BrainResponse[] responses) : IBrain
    {
        private readonly Queue<BrainResponse> _responses = new(responses);

        public BrainRequest? LastRequest { get; private set; }

        public Task<BrainResponse> ProcessAsync(BrainRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(_responses.Count > 0 ? _responses.Dequeue() : new BrainResponse());
        }
    }

    private sealed class EchoTool(string name = "sample.echo", RiskLevel risk = RiskLevel.Safe) : ITool
    {
        public string Name => name;
        public string Description => "Echo";
        public RiskLevel RiskLevel => risk;
        public string ParametersJsonSchema => "{}";

        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
            => Task.FromResult(arguments);
    }
}
