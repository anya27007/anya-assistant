// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;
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
    private IBrain? _brain;
    private readonly ToolRegistry _registry;
    private readonly IPermissionService _permissions;
    private readonly AgentOptions _options;
    private HttpClient? _local;
    private readonly IUndoableWriter? _writer;
    private readonly ICloudRuntime? _cloud;
    private readonly ISearchRuntime? _search;
    private readonly IBrainRuntime? _brains;
    private readonly ChatSettingsService _settingsService;
    private readonly ICommandSettings? _commands;
    private readonly SemaphoreSlim _gate = new(1);
    private readonly SessionSecurityState _securityState;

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
        IBrainRuntime? brainRuntime = null,
        ChatSettingsService? settingsService = null,
        ICommandSettings? commands = null,
        SessionSecurityState? securityState = null)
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
        SaveHistory = saveHistory;
        _local = localChatClient;
        _writer = writer;
        _cloud = cloudRuntime;
        _search = searchRuntime;
        _brains = brainRuntime;
        _settingsService = settingsService ?? new ChatSettingsService(cloudRuntime, searchRuntime);
        _commands = commands;
        _securityState = securityState ?? new SessionSecurityState();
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
    public bool SaveHistory { get; set; }
    public Profile User { get; private set; }
    private IUndoableWriter? Writer => _registry.Get(_writer?.Name ?? ToolNames.WriteFile) as IUndoableWriter;
    public string? UndoPath => Writer?.UndoPath;
    public string[] Tools => _registry.GetAll().Select(t => t.Name).Order().ToArray();
    public string[] Chats => _storage.ChatNames();
    public IReadOnlyList<Turn> History => Store.Recent();

    private bool PersistHistory => SaveHistory || User.Chat != DefaultChat;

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

    public async Task<Reply> Ask(string input, Func<string, Task<bool>> confirm, CancellationToken token,
        Func<string, Task>? onText = null, bool autoOpen = false, bool unlimitedIterations = false)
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
                    var undo = Writer;
                    if (undo?.UndoPath == null) return new("Нет правок для отмены.", []);
                    if (!await confirm($"Отменить последнюю правку в {undo.UndoPath}?") || Writer != undo)
                        return new("Отмена не выполнена.", []);
                    await undo.UndoAsync(token);
                    Store.Audit("studio.undo", "Executed");
                    return new("Правка отменена.", ["studio.undo"]);
                case "/cloud": return CloudCommand(value);
                case "/search" when !value.StartsWith("query ", StringComparison.OrdinalIgnoreCase): return SearchCommand(value);
                case "/config": return _settingsService.Configure(value, Mode, Model, ConfigureMode);
                case "/mode": return ModeCommand(value);
                case "/commands": return ManageCommands(value);
                case "/help": return new(
                    "/name <имя> имя пользователя\n" +
                    "/memory <текст> запомнить предпочтения\n" +
                    "/chat <название> сменить чат\n" +
                    "/history история текущего чата\n" +
                    "/forget сбросить имя и память\n" +
                    "/tools список инструментов\n" +
                    "/status режим, модель и workspace\n" +
                    "/mode [CommandOnly|Local|Cloud|plugin.ID] переключить режим\n" +
                    "/commands [add <фраза> => <действие> + <действие>] команды без ИИ\n" +
                    "/config [show|cloud|set-key|search|set] настройки Cloud/Search\n" +
                    "/cloud [use|set-key|clear-key] настройки Cloud API\n" +
                    "/search query <запрос> поиск в интернете, /search use <провайдер> [адрес] настройки\n" +
                    "/agent <запрос> отправить запрос агенту\n" +
                    "/write <путь> <текст> записать файл\n" +
                    "/undo отменить последнюю правку\n" +
                    "/help этот список\n" +
                    "/exit выход", []);
            }
            var operation = parts[0].ToLowerInvariant();
            if (operation.StartsWith('/') && operation is not "/agent" and not "/write" and not "/search")
                return new($"Неизвестная команда: {parts[0]}. Введите /help, чтобы увидеть список команд.", []);
            bool greeting = text.TrimEnd('.', '!', '?').ToLowerInvariant() is "привет" or "здравствуй" or "привет аня";
            var registered = operation.StartsWith('/') ? null : _commands?.Resolve(text);
            if (greeting && registered == null)
            {
                var hello = string.IsNullOrWhiteSpace(User.Name) ? "Привет! Я Аня." : $"Привет, {User.Name}! Я Аня.";
                Store.Save(text, hello);
                return new(hello, []);
            }
            if (operation == "/agent" && value.Length != 0) text = value;
            var brain = registered ?? _brain;
            if (Mode == BrainModes.Local && _local != null && registered == null && !operation.StartsWith('/'))
                brain = new LiveChat.StreamingBrain(_local, User, onText, Model);
            if (brain == null)
                return new("Облачный клиент отключён. Проверьте настройки и выполните /mode Cloud.", []);
            var agent = new AgentService(_securityState, brain, _registry, _permissions, _options, Store);
            async ValueTask<AgentConfirmation> Decision(ToolCallResult pending, CancellationToken ct)
            {
                var automatic = autoOpen && pending.ToolName is ToolNames.OpenApp or ToolNames.OpenSite;
                return new(!pending.RequiresExplicitConfirmation && (automatic || await confirm(pending.ConfirmationPrompt).WaitAsync(ct)));
            }
            if (operation == "/search")
            {
                var call = await agent.ExecuteToolAsync(ToolNames.WebSearch,
                    JsonSerializer.Serialize(new { query = value[6..].Trim() }), Decision, token);
                var answer = call.Status == ToolCallStatus.Executed ? SearchResults.Format(call.Result) : call.Reason;
                Store.Save(text, answer);
                return new(answer, [call.ToolName + " — " + call.Status], [ToActivity(call)]);
            }
            if (operation == "/write")
            {
                var args = value.Split(' ', 2);
                if (args.Length != 2) return new("Используйте /write файл.txt текст", []);
                var writer = Writer;
                if (writer == null) return new("Запись недоступна.", []);
                var call = await agent.ExecuteToolAsync(writer.Name, JsonSerializer.Serialize(new
                    { path = args[0], content = args[1], overwrite = true }), Decision, token);
                return new(call.Status == ToolCallStatus.Executed ? "Записано. Файл можно вернуть через /undo." : call.Reason,
                    [call.ToolName + " — " + call.Status],
                    [ToActivity(call)]);
            }
            var useProfile = registered == null && Mode is BrainModes.Cloud or BrainModes.Local or BrainModes.CommandOnly;
            var response = await agent.ProcessAsync(text, Decision, useProfile ? User : null, token, unlimitedIterations);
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
            model = CloudProfiles.NormalizeModel(model);
            if (!string.IsNullOrWhiteSpace(apiKey))
                _cloud.SaveKey(normalizedProvider, resolvedEndpoint.ToString(), apiKey.Trim());
            DisconnectCloud();
            CloudSettings settings = _cloud.Save(normalizedProvider, resolvedEndpoint.ToString(), model);
            _brain = _cloud.CreateBrain();
            Mode = BrainModes.Cloud;
            Model = settings.Model;
            string keyState = settings.HasKey ? "сохранён" : "не найден";
            return new($"Облако: {settings.Provider}, модель {settings.Model}.\nАдрес: {settings.Endpoint}\nКлюч API: {keyState}.", []);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException
            or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return new(exception.Message, []);
        }
    }

    private void DisconnectCloud()
    {
        if (Mode != BrainModes.Cloud) return;
        _brain = null;
        Model = "";
    }

    /// <summary>Переключает режим CommandOnly / Local Ollama / Cloud API без перезапуска.</summary>
    public Reply ConfigureMode(string mode)
        => ConfigureMode(mode, out _);

    public Reply ConfigureMode(string mode, out bool applied)
    {
        applied = false;
        // /config может уже записать новый профиль до пересоздания клиента.
        if (string.Equals(mode, BrainModes.Cloud, StringComparison.OrdinalIgnoreCase)) DisconnectCloud();
        if (_brains == null)
            return new("Переключение режимов недоступно в этом режиме.", []);
        try
        {
            string normalized = BrainModes.Normalize(mode);
            IBrain brain = _brains.CreateBrain(normalized);
            Model = _brains.ModelFor(normalized);
            if (normalized == BrainModes.Local)
            {
                var previous = _local;
                _local = _brains.CreateLocalChatClient();
                previous?.Dispose();
            }
            _brain = brain;
            Mode = normalized;
            applied = true;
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
                $"Режим: {mode}\nДоступные режимы: {string.Join(", ", _brains?.AvailableModes ?? BrainModes.All)}\n/mode <режим> — переключить режим.",
                []);
        }
        if (parts.Length != 1)
            return new("Использование: /mode [CommandOnly|Local|Cloud|plugin.ID]", []);
        return ConfigureMode(parts[0]);
    }

    /// <summary>Сохраняет ключ API в выбранный облачный профиль без вывода ключа в ответ или историю.</summary>
    public Reply ConfigureApiKey(string apiKey)
        => _settingsService.SaveApiKey(apiKey, Mode, ConfigureMode);

    /// <summary>Сохраняет выбранный провайдер веб-поиска. Изменение применяется со следующего запроса.</summary>
    private Reply ManageCommands(string value)
    {
        if (_commands == null)
            return new("Реестр команд недоступен.", []);

        try
        {
            if (value.Length == 0 || value.Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                var commands = _commands.List();
                return new(commands.Count == 0 ? "Команд пока нет." : string.Join(Environment.NewLine,
                    commands.Select(command => command.Describe())), []);
            }

            var parts = value.Split("=>", 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && parts[0].StartsWith("alias ", StringComparison.OrdinalIgnoreCase))
            {
                _commands.AddAlias(parts[0][6..], parts[1]);
                return new("Фраза добавлена.", []);
            }
            if (parts.Length != 2 || !parts[0].StartsWith("add ", StringComparison.OrdinalIgnoreCase))
                return new("Использование: /commands add <фраза> => <действие> + <действие> или /commands alias <фраза> => <новая фраза>", []);

            _commands.Add(parts[0][4..], parts[1].Split(" + ", StringSplitOptions.TrimEntries));
            return new("Команда добавлена.", []);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return new(exception.Message, []);
        }
    }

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
                return new(FormatSearch(_search.Load()) + "\n/search query <запрос> — поиск в интернете.\n/search use <провайдер> [адрес] — выбрать провайдера поиска.", []);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                return new(exception.Message, []);
            }
        }

        if (parts[0].Equals("use", StringComparison.OrdinalIgnoreCase) && parts.Length is 2 or 3)
            return ConfigureSearch(parts[1], parts.Length == 3 ? parts[2] : null);

        return new("Использование: /search query <запрос>, /search use <провайдер> [адрес]", []);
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
            return _settingsService.SaveApiKey(parts[1], Mode, ConfigureMode);

        if (parts[0].Equals("clear-key", StringComparison.OrdinalIgnoreCase) && parts.Length == 1)
        {
            try
            {
                CloudSettings settings = _cloud.Load();
                _cloud.ClearKey(settings.Provider, settings.Endpoint);
                DisconnectCloud();
                return new(_cloud.Load().HasKey
                    ? "Сохранённый ключ удалён. Доступен ключ из переменной окружения."
                    : "Ключ API удалён.", []);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException
                or NotSupportedException or System.ComponentModel.Win32Exception)
            {
                return new(exception.Message, []);
            }
        }

        return new("Использование: /cloud, /cloud use <openai|openrouter|custom> <модель> [адрес], /cloud set-key <ключ>, /cloud clear-key", []);
    }

    public Reply Update(Profile profile)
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
