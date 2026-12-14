using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Brains.Local;
using AnyaAssistant.Infrastructure.Persistence;
using AnyaAssistant.Platform.Applications;
using AnyaAssistant.Plugins.Code.Tools;
using AnyaAssistant.Plugins.System.Tools;
using AnyaAssistant.Plugins.Web.Tools;

namespace AnyaAssistant.Studio;

public sealed record Profile(string Name = "", string Preferences = "", string Chat = "Основной");
public sealed record Reply(string Text, string[] Actions);

public sealed class StudioSession : IDisposable
{
    public const string Model = "gpt-oss:20b";
    private readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = TimeSpan.FromMinutes(4) };
    private readonly PluginLoader _plugins;
    private readonly ToolRegistry _registry = new();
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
        Workspace = new WorkspaceManager().OpenOrCreate(workspace ?? Path.Combine(_directory, "Workspace"));
        _writer = new(Workspace);
        ITool[] tools = [new OpenAppTool(ApplicationCatalog.CreateForWindows()), new OpenYouTubeTool(), new GetDateTimeTool(),
            new GetSystemInfoTool(), new ListProcessesTool(), new GetEnvironmentTool(), new ListFilesTool(Workspace),
            new ReadFileTool(Workspace), new SearchFilesTool(Workspace), _writer, new WebFetchTool()];
        foreach (var tool in tools) _registry.Register(tool);
        if (Uri.TryCreate(Environment.GetEnvironmentVariable("ANYA_WebSearch__Endpoint"), UriKind.Absolute, out var endpoint))
            _registry.Register(new WebSearchTool(new SearXngSearchProvider(_client, endpoint)));
        _plugins = new PluginLoader(Path.Combine(AppContext.BaseDirectory, "plugins"));
        foreach (var error in _plugins.LoadInto(_registry).Failures) Console.Error.WriteLine(error.Message);
    }

    public async Task<bool> Online()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var doc = JsonDocument.Parse(await _client.GetStringAsync("api/tags", timeout.Token));
            return doc.RootElement.GetProperty("models").EnumerateArray().Any(m => m.GetProperty("name").GetString() == Model);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException) { return false; }
    }

    public string Phase { get; private set; } = "idle";
    public async Task Warmup(CancellationToken token)
    {
        Phase = "loading";
        try
        {
            using var response = await _client.PostAsJsonAsync("api/generate",
                new { model = Model, keep_alive = "45m", stream = false }, token);
            Phase = response.IsSuccessStatusCode ? "ready" : "offline";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            Phase = "offline";
        }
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
                case "/status": return new($"{Model} · {(await Online() ? "доступна" : "нет связи")}\n{Workspace}", []);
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
            if (!LiveChat.IsCommand(normalized) && !LiveChat.NeedsTools(normalized, Tools) && parts[0] != "/write")
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromMinutes(4));
                var answer = await LiveChat.Stream(_client, text, User, History, onText, deadline.Token);
                Phase = "ready";
                Store.Save(text, answer);
                return new(answer, []);
            }
            if (parts[0] == "/agent" && value.Length != 0) text = value;
            var local = new LocalOllamaBrain(_client, Model);
            var agent = new AgentService(new Router(local, User), _registry, new PermissionService(new RiskClassifier()), store: Store);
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
            var response = await agent.ProcessAsync(text, Decision, token);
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

    private sealed class Router(IBrain model, Profile user) : IBrain
    {
        public Task<BrainResponse> ProcessAsync(BrainRequest request, CancellationToken token = default)
        {
            var text = LiveChat.Normalize(request.Message);
            if (LiveChat.IsCommand(text))
                return new CommandOnlyBrain().ProcessAsync(new BrainRequest
                {
                    Message = text, ToolResults = request.ToolResults, PreviousToolCalls = request.PreviousToolCalls
                }, token);
            return model.ProcessAsync(new BrainRequest
            {
                Message = $"Ты Аня. Ответь по-русски. Имя пользователя (не изменяй написание): {user.Name}. Предпочтения: {user.Preferences}\nЗапрос: {request.Message}",
                History = request.History.TakeLast(4).Select(t => new Turn(Clip(t.Question), Clip(t.Answer))).ToArray(),
                AvailableTools = request.AvailableTools, PreviousToolCalls = request.PreviousToolCalls,
                ToolResults = request.ToolResults.Select(r => new ToolResultInfo
                    { ToolName = r.ToolName, Status = r.Status, Content = r.Content.Length > 2400 ? r.Content[..2400] + "…" : r.Content }).ToArray()
            }, token);
        }
        private static string Clip(string text) => text.Length > 450 ? text[..450] + "…" : text;
    }

    public void Dispose()
    {
        _client.Dispose();
        _plugins.Dispose();
        _gate.Dispose();
    }
}
