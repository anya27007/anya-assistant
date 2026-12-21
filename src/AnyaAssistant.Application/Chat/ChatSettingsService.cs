// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Application.Chat;

/// <summary>
/// Единая бизнес-логика команд /config, /cloud set-key и настроек Cloud/Search.
/// Хранит изменения в cloud.json/search.json/Credential Manager; UI-команды только вызывают сервис.
/// </summary>
public sealed class ChatSettingsService
{
    private readonly ICloudRuntime? _cloud;
    private readonly ISearchRuntime? _search;

    public ChatSettingsService(ICloudRuntime? cloud = null, ISearchRuntime? search = null)
    {
        _cloud = cloud;
        _search = search;
    }

    public CloudSettings? TryLoadCloud(out string? error)
    {
        error = null;
        if (_cloud == null) return null;
        try
        {
            return _cloud.Load();
        }
        catch (InvalidOperationException exception)
        {
            error = exception.Message;
            return null;
        }
    }

    public SearchSettings? TryLoadSearch(out string? error)
    {
        error = null;
        if (_search == null) return null;
        try
        {
            return _search.Load();
        }
        catch (InvalidOperationException exception)
        {
            error = exception.Message;
            return null;
        }
    }

    public string Summary(string currentMode, string currentModel)
    {
        var lines = new List<string>
        {
            $"Режим: {currentMode} ({currentModel})"
        };
        if (_search != null)
        {
            SearchSettings? search = TryLoadSearch(out string? searchError);
            lines.Add(searchError == null
                ? $"Поиск: {search!.Provider} {(string.IsNullOrWhiteSpace(search.Endpoint) ? "" : search.Endpoint)}".TrimEnd()
                : "Поиск: " + searchError);
        }
        if (_cloud != null)
        {
            CloudSettings? cloud = TryLoadCloud(out string? cloudError);
            if (cloudError != null)
            {
                lines.Add("Облако: " + cloudError);
            }
            else
            {
                lines.Add($"Облако: {cloud!.Provider}, модель {cloud.Model}, {cloud.Endpoint}");
                lines.Add($"Ключ API: {(cloud.HasKey ? "установлен" : "не задан")}");
            }
        }
        lines.Add("Команды: /config cloud <провайдер> <модель> [endpoint]; /config set-key <ключ>; " +
                  "/config search <duckduckgo|google|bing|searxng|custom|plugin.ID> [endpoint]; /config set <ключ> <значение>");
        return string.Join("\n", lines);
    }

    public Reply Configure(string arguments, string currentMode, string currentModel, Func<string, Reply> switchMode)
    {
        string[] tokens = arguments.Split(
            ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0 || tokens[0].Equals("show", StringComparison.OrdinalIgnoreCase))
            return new(Summary(currentMode, currentModel), []);

        try
        {
            if (tokens[0].Equals("set-key", StringComparison.OrdinalIgnoreCase))
            {
                if (tokens.Length != 2)
                    return new("Использование: /config set-key <ключ>", []);
                return SaveApiKey(tokens[1], currentMode, switchMode);
            }

            if (tokens[0].Equals("cloud", StringComparison.OrdinalIgnoreCase))
            {
                if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
                if (tokens.Length is not (3 or 4))
                    throw new ArgumentException("Использование: /config cloud <провайдер> <модель> [endpoint]");
                string? endpoint = tokens.Length == 4 ? tokens[3] : null;
                return new(SaveCloud(tokens[1], endpoint, tokens[2], currentMode, switchMode), []);
            }

            if (tokens[0].Equals("search", StringComparison.OrdinalIgnoreCase))
            {
                if (_search == null) throw new InvalidOperationException("Поиск не подключён.");
                if (tokens.Length is not (2 or 3))
                    throw new ArgumentException("Использование: /config search <duckduckgo|google|bing|searxng|custom|plugin.ID> [endpoint]");
                string? endpoint = tokens.Length == 3 ? tokens[2] : null;
                return new(FormatSavedSearch(_search.Save(tokens[1], endpoint)), []);
            }

            if (!tokens[0].Equals("set", StringComparison.OrdinalIgnoreCase))
                return new("Использование: /config [show], /config cloud <провайдер> <модель> [endpoint], " +
                           "/config set-key <ключ>, /config search <duckduckgo|google|bing|searxng|custom|plugin.ID> [endpoint], /config set <ключ> <значение>", []);

            string[] setParts = arguments.Split(
                ' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (setParts.Length < 3)
                return new("Использование: /config set <ключ> <значение>", []);

            return SetValue(setParts[1], setParts[2], currentMode, switchMode);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException
                or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return new(exception.Message, []);
        }
    }

    public Reply SaveApiKey(string apiKey, string currentMode, Func<string, Reply> switchMode)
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
            if (currentMode == BrainModes.Cloud)
            {
                Reply switched = switchMode(BrainModes.Cloud);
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

    private Reply SetValue(string key, string value, string currentMode, Func<string, Reply> switchMode)
    {
        string normalized = key.Trim().ToLowerInvariant();
        switch (normalized)
        {
            case "brain:provider":
                return switchMode(value);
            case "brain:cloud:provider":
            case "brain:cloud:endpoint":
            case "brain:cloud:model":
                return ConfigureCloudSetting(normalized, value, currentMode, switchMode);
            case "brain:cloud:apikey":
                return SaveApiKey(value, currentMode, switchMode);
            case "websearch:provider":
            case "websearch:endpoint":
                return ConfigureSearchSetting(normalized, value);
            default:
                return new(
                    "Ключ не поддерживается в чате. Доступно: Brain:Cloud:Provider, Brain:Cloud:Endpoint, " +
                    "Brain:Cloud:Model, Brain:Cloud:ApiKey, Brain:Provider, WebSearch:Provider, WebSearch:Endpoint.",
                    []);
        }
    }

    private Reply ConfigureCloudSetting(
        string key, string value, string currentMode, Func<string, Reply> switchMode)
    {
        if (_cloud == null) return new("Облако не подключено.", []);
        CloudSettings current = _cloud.Load();
        string provider = current.Provider;
        string endpoint = current.Endpoint;
        string model = current.Model;
        if (key == "brain:cloud:provider")
        {
            provider = CloudProfiles.NormalizeProvider(value);
            endpoint = provider == CloudProfiles.Custom
                ? (provider == current.Provider ? current.Endpoint : string.Empty)
                : CloudProfiles.DefaultEndpoint(provider);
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

        string text = SaveCloud(provider, string.IsNullOrWhiteSpace(endpoint) ? null : endpoint, model, currentMode, switchMode);
        return new(text, []);
    }

    private string SaveCloud(
        string provider, string? endpoint, string model, string currentMode, Func<string, Reply> switchMode)
    {
        if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
        CloudSettings saved = _cloud.Save(
            provider, string.IsNullOrWhiteSpace(endpoint) ? null : endpoint, model);
        string text = $"Настройки облака сохранены. Ключ API задаётся отдельно.\n" +
                      $"Провайдер: {saved.Provider}\nМодель: {saved.Model}\nEndpoint: {saved.Endpoint}";
        if (currentMode == BrainModes.Cloud)
        {
            Reply switched = switchMode(BrainModes.Cloud);
            text += "\n" + switched.Text;
        }
        return text;
    }

    private Reply ConfigureSearchSetting(string key, string value)
    {
        if (_search == null) return new("Поиск не подключён.", []);
        SearchSettings current = _search.Load();
        if (key == "websearch:provider")
        {
            if (SearchProviders.NeedsEndpoint(value) && string.IsNullOrWhiteSpace(current.Endpoint))
                return new("Для searxng укажите endpoint: /config search searxng <https://...>", []);
            return new(FormatSavedSearch(
                _search.Save(value, SearchProviders.NeedsEndpoint(value) ? current.Endpoint : null)), []);
        }
        if (!SearchProviders.NeedsEndpoint(current.Provider))
            return new("Сначала задайте /config set WebSearch:Provider searxng.", []);
        return new(FormatSavedSearch(_search.Save(current.Provider, value)), []);
    }

    private static string FormatSavedSearch(SearchSettings settings) =>
        $"Настройки поиска сохранены.\nПровайдер: {settings.Provider}\nEndpoint: " +
        (string.IsNullOrWhiteSpace(settings.Endpoint) ? "(не требуется)" : settings.Endpoint);
}
