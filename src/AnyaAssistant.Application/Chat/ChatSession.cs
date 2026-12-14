// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Tools;

namespace AnyaAssistant.Application.Chat;

/// <summary>
/// Единое ядро диалога для CLI TUI, Studio Console и Desktop/Web UI.
/// Профиль, выбор чата, история, команды и маршрутизация запросов живут здесь,
/// а оболочки отвечают только за отображение и способ подтверждения действий.
/// </summary>
public sealed class ChatSession : IDisposable
{
    public const string DefaultChat = "Основной";

    private readonly IChatSessionStorage _storage;
    private IBrain _brain;
    private readonly ToolRegistry _registry;
    private readonly IPermissionService _permissions;
    private readonly AgentOptions _options;
    private readonly bool _saveHistory;
    private HttpClient? _local;
    private readonly IUndoableWriter? _writer;
    private readonly ICloudRuntime? _cloud;
    private readonly ISearchRuntime? _search;
    private readonly IBrainRuntime? _brains;
    private readonly SemaphoreSlim _gate = new(1);

    public ChatSession(
        IChatSessionStorage storage,
        IBrain brain,
        ToolRegistry registry,
        IPermissionService permissions,
        AgentOptions options,
        string mode,
        string model,
        string workspace,
        bool saveHistory,
        HttpClient? localChatClient = null,
        IUndoableWriter? writer = null,
        string? initialChat = null,
        ICloudRuntime? cloudRuntime = null,
        ISearchRuntime? searchRuntime = null,
        IBrainRuntime? brainRuntime = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(options);

        _storage = storage;
        _brain = brain;
        _registry = registry;
        _permissions = permissions;
        _options = options;
        _saveHistory = saveHistory;
        _local = localChatClient;
        _writer = writer;
        _cloud = cloudRuntime;
        _search = searchRuntime;
        _brains = brainRuntime;
        Mode = mode;
        Model = model;
        Workspace = workspace;
        var profile = storage.LoadProfile();
        User = string.IsNullOrWhiteSpace(initialChat)
            ? profile
            : profile with { Chat = initialChat.Trim() };
    }

    public string Mode { get; private set; }
    public string Model { get; private set; }
    public string Workspace { get; }
    public bool SaveHistory => _saveHistory;
    public Profile User { get; private set; }
    public string? UndoPath => _writer?.UndoPath;
    public string[] Tools => _registry.GetAll().Select(t => t.Name).Order().ToArray();
    public string[] Chats => _storage.ChatNames();
    public IReadOnlyList<Turn> History => Store.Recent();

    private bool PersistHistory => _saveHistory || User.Chat != DefaultChat;

    private IConversationStore Store => _storage.GetStore(User.Chat, PersistHistory);

    public void AuditRejection() => Store.Audit("ui.message", "Rejected");

    /// <summary>
    /// Единый каталог данных для всех оболочек: явный путь, затем ANYA_DATA,
    /// затем устаревший ANYA_STUDIO_DATA, затем %LOCALAPPDATA%\AnyaAssistant.
    /// </summary>
    public static string ResolveDataDirectory(string? directory = null)
    {
        var configured = FirstNotEmpty(directory,
            Environment.GetEnvironmentVariable("ANYA_DATA"),
            Environment.GetEnvironmentVariable("ANYA_STUDIO_DATA"));
        return configured ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnyaAssistant");
    }

    private static string? FirstNotEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    /// <summary>Общий флаг сохранения открытой истории чата по умолчанию.</summary>
    public static bool ReadSaveHistory()
    {
        var value = Environment.GetEnvironmentVariable("ANYA_SAVE_HISTORY")?.Trim();
        return value == "1" || (bool.TryParse(value, out var flag) && flag);
    }

    /// <summary>
    /// Определяет сессию для сохранения истории: выбранный чат сохраняется всегда,
    /// чат по умолчанию — только при <c>ANYA_SAVE_HISTORY=1</c>.
    /// </summary>
    public static string? ResolveHistorySession(string? configuredSession)
    {
        string? requested = string.IsNullOrWhiteSpace(configuredSession)
            ? null
            : configuredSession.Trim();
        string chat = requested ?? DefaultChat;
        return string.Equals(chat, DefaultChat, StringComparison.Ordinal)
            ? (ReadSaveHistory() ? chat : null)
            : chat;
    }

    public async Task<Reply> Ask(string input, Func<string, Task<bool>> confirm, CancellationToken token, Func<string, Task>? onText = null)
    {
        ArgumentNullException.ThrowIfNull(confirm);

        var text = input.Trim();
        if (text.Length is 0 or > 4096) throw new ArgumentException("Текст от 1 до 4096 символов.");
        if (!await _gate.WaitAsync(0, token)) throw new InvalidOperationException("Дождитесь завершения текущего запроса.");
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
                case "/history": return new(string.Join("\n", History.Select(h => $"Вы: {h.Question}\nАня: {h.Answer}")), []);
                case "/undo":
                    if (_writer?.UndoPath == null) return new("Нет правок для отмены.", []);
                    if (!await confirm($"Отменить последнюю правку в {_writer.UndoPath}?")) return new("Отмена не выполнена.", []);
                    await _writer.UndoAsync(token);
                    Store.Audit("studio.undo", "Executed");
                    return new("Правка отменена.", ["studio.undo"]);
                case "/cloud": return CloudCommand(value);
                case "/search": return SearchCommand(value);
                case "/config": return ConfigCommand(value);
                case "/mode": return ModeCommand(value);
                case "/help": return new("/chat сменить чат /history история /name имя /memory предпочтения /forget сброс профиля\n/tools инструменты /agent запрос агенту /status состояние /cloud облако /write записать текст /undo отмена /exit выход", []);
            }
            if (parts[0].StartsWith('/') && parts[0] is not "/agent" and not "/write")
                return new($"Неизвестная команда: {parts[0]}. Введите /help, чтобы увидеть список команд.", []);
            var normalized = ChatIntent.Normalize(text);
            if (normalized is "привет" or "здравствуй" or "привет аня" or "привет!")
            {
                var hello = string.IsNullOrWhiteSpace(User.Name) ? "Привет! Я Аня." : $"Привет, {User.Name}! Я Аня.";
                Store.Save(text, hello);
                return new(hello, []);
            }
            if (Mode == BrainModes.Local && _local != null && !ChatIntent.IsCommand(normalized) && !ChatIntent.NeedsTools(normalized, Tools) && parts[0] != "/write")
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromMinutes(4));
                var answer = await LiveChat.Stream(_local, text, User, History, onText, deadline.Token, Model);
                Store.Save(text, answer);
                return new(answer, []);
            }
            if (parts[0] == "/agent" && value.Length != 0) text = value;
            var agent = new AgentService(_brain, _registry, _permissions, _options, Store);
            async ValueTask<AgentConfirmation> Decision(ToolCallResult pending, CancellationToken ct)
                => new(!pending.RequiresExplicitConfirmation && await confirm(pending.ConfirmationPrompt).WaitAsync(ct));
            if (parts[0] == "/write")
            {
                var args = value.Split(' ', 2);
                if (args.Length != 2) return new("Используйте /write файл.txt текст", []);
                if (_writer == null) return new("Запись недоступна.", []);
                var call = await agent.ExecuteToolAsync(_writer.Name, JsonSerializer.Serialize(new
                    { path = args[0], content = args[1], overwrite = true }), Decision, token);
                return new(call.Status == ToolCallStatus.Executed ? "Записано. Файл можно вернуть через /undo." : call.Reason,
                    [call.ToolName + " — " + call.Status],
                    [ToActivity(call)]);
            }
            var response = await agent.ProcessAsync(ChatIntent.IsCommand(normalized) ? normalized : text, Decision, token);
            return new(response.IterationLimitReached
                    ? "Достигнут лимит итераций агента. Запрос остановлен."
                    : response.BrainText,
                response.ToolCalls.Select(t => t.ToolName + " — " + t.Status).ToArray(),
                response.ToolCalls.Select(ToActivity).ToArray());
        }
        finally { _gate.Release(); }
    }

    private static ChatToolResult ToActivity(ToolCallResult call) => new(
        call.ToolName,
        call.Status.ToString(),
        call.Status == ToolCallStatus.Executed ? call.Result : call.Reason);

    /// <summary>Сохраняет настройки облака и ключ, переключая текущий мозг на облачный.</summary>
    public Reply ConfigureCloud(string provider, string? endpoint, string model, string? apiKey)
    {
        if (_cloud == null) return new("Облачный профиль недоступен в этом режиме.", []);
        try
        {
            string normalizedProvider = CloudProfiles.NormalizeProvider(provider, endpoint);
            Uri resolvedEndpoint = CloudProfiles.ResolveEndpoint(normalizedProvider, endpoint);
            if (!string.IsNullOrWhiteSpace(apiKey))
                _cloud.SaveKey(normalizedProvider, resolvedEndpoint.ToString(), apiKey.Trim());
            CloudSettings settings = _cloud.Save(normalizedProvider, resolvedEndpoint.ToString(), model);
            _brain = _cloud.CreateBrain();
            Mode = BrainModes.Cloud;
            Model = settings.Model;
            string keyState = _cloud.Load().HasKey ? "сохранён" : "не найден";
            return new($"Облако: {settings.Provider}, модель {settings.Model}.\nАдрес: {settings.Endpoint}\nКлюч API: {keyState}.", []);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException
            or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return new(exception.Message, []);
        }
    }

    /// <summary>Переключает режим CommandOnly / Local Ollama / Cloud API без перезапуска.</summary>
    public Reply ConfigureMode(string mode)
    {
        if (_brains == null)
            return new("Переключение режимов недоступно в этом режиме.", []);
        try
        {
            string normalized = BrainModes.Normalize(mode);
            IBrain brain = _brains.CreateBrain(normalized);
            if (normalized == BrainModes.Local && _local == null)
                _local = _brains.CreateLocalChatClient();
            _brain = brain;
            Mode = normalized;
            Model = _brains.ModelFor(normalized);
            string model = string.IsNullOrWhiteSpace(Model) ? "" : $", модель: {Model}";
            return new($"Режим переключён: {BrainModes.DisplayName(Mode)}{model}.", []);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException
                or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return new(exception.Message, []);
        }
    }

    private Reply ModeCommand(string value)
    {
        string[] parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            string mode = string.IsNullOrWhiteSpace(Model)
                ? Mode
                : $"{Mode} ({Model})";
            return new(
                $"Режим: {mode}\nДоступные режимы: {string.Join(", ", BrainModes.All)}\n/mode <CommandOnly|Local|Cloud> — переключить режим.",
                []);
        }
        if (parts.Length != 1)
            return new("Использование: /mode [CommandOnly|Local|Cloud]", []);
        return ConfigureMode(parts[0]);
    }

    /// <summary>Сохраняет ключ API в выбранный облачный профиль без вывода ключа в ответ или историю.</summary>
    public Reply ConfigureApiKey(string apiKey)
    {
        if (_cloud == null) return new("Облачный профиль недоступен в этом режиме.", []);
        try
        {
            string key = apiKey.Trim();
            if (key.Length is 0 or > 512 || key.Any(char.IsControl))
                return new("Некорректный ключ API.", []);
            CloudSettings current = _cloud.Load();
            _cloud.SaveKey(current.Provider, current.Endpoint, key);
            string text = $"Ключ API сохранён для {current.Provider} ({current.Endpoint}).";
            if (Mode == BrainModes.Cloud)
            {
                Reply switched = ConfigureMode(BrainModes.Cloud);
                text += "\n" + switched.Text;
            }
            else
            {
                text += "\nПереключить режим: /mode Cloud";
            }
            return new(text, []);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException
                or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return new(exception.Message, []);
        }
    }

    private Reply ConfigCommand(string value)
    {
        string[] tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length > 0 && tokens[0].Equals("set-key", StringComparison.OrdinalIgnoreCase))
        {
            if (tokens.Length != 2)
                return new("Использование: /config set-key <ключ>", []);
            return ConfigureApiKey(tokens[1]);
        }

        string[] parts = value.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts[0].Equals("show", StringComparison.OrdinalIgnoreCase))
        {
            var lines = new List<string>
            {
                $"Режим: {Mode} ({Model})",
                $"Поиск: {_search?.Load().Provider ?? "(недоступен)"}"
            };
            if (_cloud != null)
            {
                try
                {
                    CloudSettings cloud = _cloud.Load();
                    lines.Add($"Облако: {cloud.Provider} {cloud.Model} {cloud.Endpoint}");
                    lines.Add($"Ключ API: {(cloud.HasKey ? "установлен" : "не задан")}");
                }
                catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
                {
                    lines.Add("Облако: " + exception.Message);
                }
            }
            lines.Add("Команды: /config cloud <провайдер> <модель> [endpoint]; /config set <ключ> <значение>");
            return new(string.Join("\n", lines), []);
        }

        try
        {
            if (parts[0].Equals("cloud", StringComparison.OrdinalIgnoreCase) && parts.Length is 2 or 3)
            {
                // /config cloud <провайдер> <модель> [endpoint] разбивается на 3 части.
                return new("Использование: /config set Brain:Cloud:Model <модель> или /cloud use <провайдер> <модель> [endpoint]", []);
            }

            if (!parts[0].Equals("set", StringComparison.OrdinalIgnoreCase) || parts.Length < 3)
                return new("Использование: /config [show], /config set <ключ> <значение>", []);

            string key = parts[1].Trim().ToLowerInvariant();
            string setting = parts[2].Trim();
            switch (key)
            {
                case "brain:provider":
                    return ConfigureMode(setting);
                case "brain:cloud:provider":
                case "brain:cloud:endpoint":
                case "brain:cloud:model":
                    return ConfigureCloudSetting(key, setting);
                case "brain:cloud:apikey":
                    return ConfigureApiKey(setting);
                case "websearch:provider":
                case "websearch:endpoint":
                    return ConfigureSearchSetting(key, setting);
                default:
                    return new("Ключ не поддерживается в чате: " + parts[1], []);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return new(exception.Message, []);
        }
    }

    private Reply ConfigureCloudSetting(string key, string value)
    {
        if (_cloud == null) return new("Облако не подключено.", []);
        CloudSettings current = _cloud.Load();
        string provider = current.Provider;
        string endpoint = current.Endpoint;
        string model = current.Model;
        if (key == "brain:cloud:provider")
        {
            provider = CloudProfiles.NormalizeProvider(value);
            endpoint = provider == CloudProfiles.Custom ? string.Empty : CloudProfiles.DefaultEndpoint(provider);
            if (provider == CloudProfiles.Custom && string.IsNullOrWhiteSpace(endpoint))
                return new("Для custom используйте /cloud use custom <модель> <https://...>", []);
        }
        else if (key == "brain:cloud:endpoint")
        {
            endpoint = value;
        }
        else
        {
            model = value;
        }
        CloudSettings saved = _cloud.Save(provider, string.IsNullOrWhiteSpace(endpoint) ? null : endpoint, model);
        string text = $"Облако сохранено: {saved.Provider}, модель {saved.Model}, {saved.Endpoint}.";
        if (Mode == BrainModes.Cloud)
        {
            Reply switched = ConfigureMode(BrainModes.Cloud);
            text += "\n" + switched.Text;
        }
        return new(text, []);
    }

    private Reply ConfigureSearchSetting(string key, string value)
    {
        if (_search == null) return new("Поиск не подключён.", []);
        SearchSettings current = _search.Load();
        if (key == "websearch:provider")
        {
            SearchSettings saved = _search.Save(value, SearchProviders.NeedsEndpoint(value) ? current.Endpoint : null);
            return new($"Поиск: {saved.Provider}, {saved.Endpoint}", []);
        }
        if (!SearchProviders.NeedsEndpoint(current.Provider))
            return new("Сначала задайте /config set WebSearch:Provider searxng.", []);
        SearchSettings result = _search.Save(current.Provider, value);
        return new($"Поиск: {result.Provider}, {result.Endpoint}", []);
    }

    /// <summary>Сохраняет выбранный провайдер веб-поиска. Изменение применяется со следующего запроса.</summary>
    public Reply ConfigureSearch(string provider, string? endpoint)
    {
        if (_search == null) return new("Провайдер поиска недоступен в этом режиме.", []);
        try
        {
            SearchSettings settings = _search.Save(provider, endpoint);
            return new(FormatSearch(settings), []);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            return new(exception.Message, []);
        }
    }

    private Reply SearchCommand(string value)
    {
        if (_search == null) return new("Провайдер поиска недоступен в этом режиме.", []);
        string[] parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            try
            {
                return new(FormatSearch(_search.Load()) + "\n/search use <bing|searxng> [адрес] — выбрать провайдера поиска.", []);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                return new(exception.Message, []);
            }
        }

        if (parts[0].Equals("use", StringComparison.OrdinalIgnoreCase) && parts.Length is 2 or 3)
            return ConfigureSearch(parts[1], parts.Length == 3 ? parts[2] : null);

        return new("Использование: /search, /search use <bing|searxng> [адрес]", []);
    }

    private string FormatSearch(SearchSettings settings)
    {
        string endpoint = string.IsNullOrWhiteSpace(settings.Endpoint) ? "(не требуется)" : settings.Endpoint;
        string available = string.Join(", ", _search?.AvailableProviders ?? SearchProviders.All);
        return $"Провайдер поиска: {settings.Provider}\nАдрес: {endpoint}\nДоступные провайдеры: {available}";
    }

    private Reply CloudCommand(string value)
    {
        if (_cloud == null) return new("Облачный профиль недоступен в этом режиме.", []);
        string[] parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            try
            {
                CloudSettings settings = _cloud.Load();
                string key = settings.HasKey ? "сохранён" : "не найден";
                return new(
                    $"Облачный провайдер: {settings.Provider}\nАдрес: {settings.Endpoint}\nМодель: {(settings.Model.Length == 0 ? "(не задана)" : settings.Model)}\nКлюч API: {key}\n" +
                    "/cloud use <openai|openrouter|custom> <модель> [адрес] — выбрать облако без ввода ключа.\n" +
                    "Ключ задайте в настройках Desktop или командой anya-assistant cloud set-key <ключ>.", []);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                return new(exception.Message, []);
            }
        }

        if (parts[0].Equals("use", StringComparison.OrdinalIgnoreCase)
            && parts.Length is 3 or 4)
        {
            return ConfigureCloud(parts[1], parts.Length == 4 ? parts[3] : null, parts[2], null);
        }

        if (parts[0].Equals("set-key", StringComparison.OrdinalIgnoreCase) && parts.Length == 2)
            return ConfigureApiKey(parts[1]);

        if (parts[0].Equals("clear-key", StringComparison.OrdinalIgnoreCase) && parts.Length == 1)
        {
            try
            {
                CloudSettings settings = _cloud.Load();
                _cloud.ClearKey(settings.Provider, settings.Endpoint);
                return new("Ключ API удалён.", []);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException
                or NotSupportedException or System.ComponentModel.Win32Exception)
            {
                return new(exception.Message, []);
            }
        }

        return new("Использование: /cloud, /cloud use <openai|openrouter|custom> <модель> [адрес], /cloud set-key <ключ>, /cloud clear-key", []);
    }

    private Reply Update(Profile profile)
    {
        if (profile.Chat.Any(char.IsControl) || profile.Name.Any(char.IsControl) || profile.Name.Length > 60 || profile.Preferences.Length > 500 || profile.Chat.Length is 0 or > 64)
            throw new ArgumentException("Имя до 60 символов, предпочтения до 500, название чата от 1 до 64.");
        _storage.SaveProfile(profile);
        User = profile;
        return new($"Сохранено в чат «{profile.Chat}»", []);
    }

    public void Dispose()
    {
        _local?.Dispose();
        _gate.Dispose();
    }
}
