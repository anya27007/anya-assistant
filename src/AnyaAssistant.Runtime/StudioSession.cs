using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AnyaAssistant.Infrastructure.Security;
using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Brains.Local;
using AnyaAssistant.Infrastructure.Persistence;

namespace AnyaAssistant.Studio;

public sealed record Profile(string Name = "", string Preferences = "", string Chat = "Основной");
public sealed record Reply(string Text, string[] Actions);

public sealed class StudioSession : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly IBrain _brain;
    private readonly HttpClient? _local;
    public string Mode { get; }
    public string Model { get; }
    public void AuditRejection() => Store.Audit("ui.message", "Rejected");
    private readonly ToolRegistry _registry;
    private readonly string _directory;
    private readonly string _profile;
    private readonly ReviewedWriter _writer;
    private readonly SemaphoreSlim _gate = new(1);
    public Profile User { get; private set; }
    public string Workspace { get; }
    public string? UndoPath => _writer.UndoPath;
    public string[] Tools => _registry.GetAll().Select(t => t.Name).Order().ToArray();
    private ConversationStore Store => new(_directory, User.Chat);

    public StudioSession(string? directory = null, string? workspace = null)
    {
        _directory = directory ?? Environment.GetEnvironmentVariable("ANYA_STUDIO_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnyaStudio");
        Directory.CreateDirectory(_directory);
        _profile = Path.Combine(_directory, "profile.json");
        User = File.Exists(_profile) ? JsonSerializer.Deserialize<Profile>(File.ReadAllText(_profile)) ?? new() : new();
        var configPath = Environment.GetEnvironmentVariable("ANYA_CONFIG");
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile(configPath == null ? "appsettings.json" : Path.GetFullPath(configPath),
                optional: configPath == null)
            .AddEnvironmentVariables("ANYA_").Build();
        Workspace = new WorkspaceManager().OpenOrCreate(workspace ?? config["Workspace:Root"] ?? Path.Combine(_directory, "Workspace"));
        _writer = new(Workspace);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISecretStore, WindowsSecretStore>();
        RuntimeServices.Add(services, config, Workspace, _writer);
        _services = services.BuildServiceProvider();
        _registry = _services.GetRequiredService<ToolRegistry>();
        _brain = _services.GetRequiredService<IBrain>();
        Mode = _brain is CommandOnlyBrain ? "CommandOnly" : _brain is LocalOllamaBrain ? "Local" : "Cloud";
        var profile = Mode == "CommandOnly" ? config["Brain:Fallback"]?.Trim().ToLowerInvariant() : Mode.ToLowerInvariant();
        Model = string.IsNullOrEmpty(profile) ? "" : config[$"Brain:{profile}:Model"] ?? "";
        if (profile == "local")
            _local = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(config["Brain:Local:Endpoint"] ?? "http://localhost:11434/"),
                Timeout = TimeSpan.FromMinutes(4)
            };
    }

    public string[] Chats => Store.ChatNames();
    public IReadOnlyList<Turn> History => Store.Recent();

    public async Task<Reply> Ask(string input, Func<string, Task<bool>> confirm, CancellationToken token, Func<string, Task>? onText = null)
    {
        var text = input.Trim();
        if (text.Length is 0 or > 4096) throw new ArgumentException("Введите от 1 до 4096 символов.");
        if (!await _gate.WaitAsync(0, token)) throw new InvalidOperationException("Сначала завершите текущий запрос.");
        try
        {
            var parts = text.Split(' ', 2, StringSplitOptions.TrimEntries);
            var value = parts.Length > 1 ? parts[1] : "";
            switch (parts[0].ToLowerInvariant())
            {
                case "/name": return Update(User with { Name = value });
                case "/memory": return Update(User with { Preferences = value });
                case "/chat": return Update(User with { Chat = value });
                case "/forget": return Update(new Profile(Chat: User.Chat));
                case "/tools": return new(string.Join("\n", Tools), []);
                case "/status": return new($"{Mode} {Model}\n{Workspace}", []);
                case "/history": return new(string.Join("\n", History.Select(h => $"Вы › {h.Question}\nАня › {h.Answer}")), []);
                case "/undo":
                    if (UndoPath == null) return new("Нет правок для отмены.", []);
                    if (!await confirm($"Отменить последнюю запись в {UndoPath}?")) return new("Отмена не выполнена.", []);
                    await _writer.UndoAsync(token);
                    Store.Audit("studio.undo", "Executed");
                    return new("Правка отменена.", ["studio.undo"]);
                case "/help": return new("/chat название · /history · /name имя · /memory предпочтения · /forget\n/tools · /agent запрос · /status · /write файл текст · /undo · /exit", []);
            }
            var normalized = LiveChat.Normalize(text);
            if (normalized is "привет" or "здравствуй" or "привет аня" or "аня")
            {
                var hello = string.IsNullOrWhiteSpace(User.Name) ? "Привет! Я слушаю." : $"Привет, {User.Name}! Я слушаю.";
                Store.Save(text, hello);
                return new(hello, []);
            }
            if (_local != null && !LiveChat.IsCommand(normalized) && !LiveChat.NeedsTools(normalized, Tools) && parts[0] != "/write")
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromMinutes(4));
                var answer = await LiveChat.Stream(_local, text, User, History, onText, deadline.Token, Model);
                Store.Save(text, answer);
                return new(answer, []);
            }
            if (parts[0] == "/agent" && value.Length != 0) text = value;
            var agent = new AgentService(_brain, _registry, _services.GetRequiredService<IPermissionService>(),
                _services.GetRequiredService<AgentOptions>(), Store);
            async ValueTask<AgentConfirmation> Decision(ToolCallResult pending, CancellationToken ct)
                => new(!pending.RequiresExplicitConfirmation && await confirm(pending.ConfirmationPrompt).WaitAsync(ct));
            if (parts[0] == "/write")
            {
                var args = value.Split(' ', 2);
                if (args.Length != 2) return new("Используйте /write файл.txt текст", []);
                var call = await agent.ExecuteToolAsync(_writer.Name, JsonSerializer.Serialize(new
                    { path = args[0], content = args[1], overwrite = true }), Decision, token);
                return new(call.Status == ToolCallStatus.Executed ? "Сохранено. Для отмены введите /undo." : call.Reason, [call.ToolName + " · " + call.Status]);
            }
            var response = await agent.ProcessAsync(LiveChat.IsCommand(normalized) ? normalized : text, Decision, token);
            return new(response.IterationLimitReached ? "Достигнут лимит шагов. Проверьте выполненные действия." : response.BrainText,
                response.ToolCalls.Select(t => t.ToolName + " · " + t.Status).ToArray());
        }
        finally { _gate.Release(); }
    }

    private Reply Update(Profile profile)
    {
        if (profile.Chat.Any(char.IsControl) || profile.Name.Any(char.IsControl) || profile.Name.Length > 60 || profile.Preferences.Length > 500 || profile.Chat.Length is 0 or > 64)
            throw new ArgumentException("Имя до 60 символов, память до 500, название чата от 1 до 64.");
        File.WriteAllText(_profile + ".tmp", JsonSerializer.Serialize(profile));
        File.Move(_profile + ".tmp", _profile, true);
        User = profile;
        return new($"Сохранено · чат «{profile.Chat}»", []);
    }

    public void Dispose()
    {
        _local?.Dispose();
        _services.Dispose();
        _gate.Dispose();
    }
}
