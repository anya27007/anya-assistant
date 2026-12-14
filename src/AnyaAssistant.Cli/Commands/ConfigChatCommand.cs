// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда /config: показывает и меняет настройки облака/поиска прямо в CLI-чате.</summary>
internal sealed class ConfigChatCommand : IChatCommand
{
    private readonly IConfiguration _configuration;
    private readonly CliSettings _settings;
    private readonly ICloudRuntime? _cloud;
    private readonly ISearchRuntime? _search;
    private readonly ChatSession? _session;

    public ConfigChatCommand(
        IConfiguration configuration,
        CliSettings settings,
        ICloudRuntime? cloud = null,
        ISearchRuntime? search = null,
        ChatSession? session = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(settings);
        _configuration = configuration;
        _settings = settings;
        _cloud = cloud;
        _search = search;
        _session = session;
    }

    public string Name => "/config";

    public string Description => "Показать или изменить настройки: /config, /config cloud, /config set <ключ> <значение>";

    public ValueTask ExecuteAsync(ChatCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            string args = context.Arguments.Trim();
            if (args.Length == 0 || args.Equals("show", StringComparison.OrdinalIgnoreCase))
            {
                context.Host.WriteSystemMessage(FormatSettings());
                return ValueTask.CompletedTask;
            }

            string[] tokens = args.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (tokens[0].Equals("cloud", StringComparison.OrdinalIgnoreCase))
            {
                context.Host.WriteSystemMessage(ConfigureCloudShortcut(tokens));
                return ValueTask.CompletedTask;
            }

            if (tokens[0].Equals("set-key", StringComparison.OrdinalIgnoreCase))
            {
                if (tokens.Length != 2)
                {
                    context.Host.WriteSystemMessage("Использование: /config set-key <ключ>");
                    return ValueTask.CompletedTask;
                }
                context.Host.WriteSystemMessage(SetApiKey(tokens[1]));
                return ValueTask.CompletedTask;
            }

            if (tokens[0].Equals("search", StringComparison.OrdinalIgnoreCase))
            {
                context.Host.WriteSystemMessage(ConfigureSearchShortcut(tokens));
                return ValueTask.CompletedTask;
            }

            if (tokens[0].Equals("set", StringComparison.OrdinalIgnoreCase))
            {
                string[] setParts = args.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (setParts.Length < 3)
                {
                    context.Host.WriteSystemMessage("Использование: /config set <ключ> <значение>");
                    return ValueTask.CompletedTask;
                }
                context.Host.WriteSystemMessage(SetValue(setParts[1], setParts[2]));
                return ValueTask.CompletedTask;
            }

            context.Host.WriteSystemMessage(
                "Использование: /config [show], /config cloud <провайдер> <модель> [endpoint], " +
                "/config set-key <ключ>, /config search <bing|searxng> [endpoint], /config set <ключ> <значение>");
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException
                or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            context.Host.WriteSystemMessage("Ошибка: " + exception.Message);
        }

        return ValueTask.CompletedTask;
    }

    private string FormatSettings()
    {
        SortedDictionary<string, string> settings = CommandInfo.Settings(_configuration, _settings);
        if (_cloud != null)
        {
            try
            {
                CloudSettings cloud = _cloud.Load();
                settings["Brain:Cloud:Provider"] = cloud.Provider;
                settings["Brain:Cloud:Endpoint"] = cloud.Endpoint;
                settings["Brain:Cloud:Model"] = string.IsNullOrWhiteSpace(cloud.Model)
                    ? "(не задана)"
                    : cloud.Model;
                settings["Brain:Cloud:ApiKey"] = cloud.HasKey ? "[установлен]" : "(не задан)";
            }
            catch (InvalidOperationException exception)
            {
                settings["Brain:Cloud"] = exception.Message;
            }
        }

        if (_search != null)
        {
            try
            {
                SearchSettings search = _search.Load();
                settings["WebSearch:Provider"] = search.Provider;
                settings["WebSearch:Endpoint"] = string.IsNullOrWhiteSpace(search.Endpoint)
                    ? "(не требуется)"
                    : search.Endpoint;
            }
            catch (InvalidOperationException exception)
            {
                settings["WebSearch"] = exception.Message;
            }
        }

        return CommandInfo.FormatSettings(settings) +
               "\n\nКоманды: /config cloud <provider> <model> [endpoint]; /config set-key <ключ>; " +
               "/config search <bing|searxng> [endpoint]; /config set <ключ> <значение>.";
    }

    private string ConfigureCloudShortcut(string[] parts)
    {
        if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
        if (parts.Length is not (3 or 4))
            throw new ArgumentException("Использование: /config cloud <провайдер> <модель> [endpoint]");
        string? endpoint = parts.Length == 4 ? parts[3] : null;
        return SaveCloud(parts[1], endpoint, parts[2]);
    }

    private string SetValue(string key, string value)
    {
        string normalized = key.Trim().ToLowerInvariant();
        switch (normalized)
        {
            case "brain:cloud:provider":
                return SetCloudProvider(value);
            case "brain:cloud:endpoint":
                return SetCloudEndpoint(value);
            case "brain:cloud:model":
                return SetCloudModel(value);
            case "brain:cloud:apikey":
                return SetApiKey(value);
            case "brain:provider":
                if (_session == null) throw new InvalidOperationException("Переключение режима недоступно.");
                return _session.ConfigureMode(value).Text;
            case "websearch:provider":
                return SetSearchProvider(value);
            case "websearch:endpoint":
                return SetSearchEndpoint(value);
            default:
                throw new InvalidOperationException(
                    "Ключ не поддерживается в чате. Доступно: Brain:Cloud:Provider, Brain:Cloud:Endpoint, " +
                    "Brain:Cloud:Model, Brain:Provider, WebSearch:Provider, WebSearch:Endpoint.");
        }
    }

    private string ConfigureSearchShortcut(string[] parts)
    {
        if (_search == null) throw new InvalidOperationException("Поиск не подключён.");
        if (parts.Length is not (2 or 3))
            throw new ArgumentException("Использование: /config search <bing|searxng> [endpoint]");
        string? endpoint = parts.Length == 3 ? parts[2] : null;
        return FormatSavedSearch(_search.Save(parts[1], endpoint));
    }

    private string SetCloudProvider(string value)
    {
        if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
        CloudSettings current = _cloud.Load();
        string provider = CloudProfiles.NormalizeProvider(value);
        string? endpoint = provider == current.Provider ? current.Endpoint : null;
        if (provider == CloudProfiles.Custom &&
            (provider != current.Provider || string.IsNullOrWhiteSpace(current.Endpoint)))
            throw new InvalidOperationException(
                "Для custom укажите endpoint: /config cloud custom <модель> <https://...>");
        return SaveCloud(provider, endpoint, current.Model);
    }

    private string SetCloudEndpoint(string value)
    {
        if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
        CloudSettings current = _cloud.Load();
        return SaveCloud(current.Provider, value, current.Model);
    }

    private string SetCloudModel(string value)
    {
        if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
        CloudSettings current = _cloud.Load();
        return SaveCloud(current.Provider, current.Endpoint, value);
    }

    private string SaveCloud(string provider, string? endpoint, string model)
    {
        CloudSettings saved = _cloud!.Save(provider, string.IsNullOrWhiteSpace(endpoint) ? null : endpoint, model);
        string text = FormatSavedCloud(saved);
        if (_session != null && _session.Mode == BrainModes.Cloud)
        {
            Reply switched = _session.ConfigureMode(BrainModes.Cloud);
            text += "\n" + switched.Text;
        }
        return text;
    }

    private static string FormatSavedCloud(CloudSettings settings)
    {
        string mode = "Настройки облака сохранены. Ключ API задаётся отдельно.";
        return $"{mode}\nПровайдер: {settings.Provider}\nEndpoint: {settings.Endpoint}";
    }

    private string SetApiKey(string value)
    {
        if (_cloud == null) throw new InvalidOperationException("Облако не подключено.");
        string key = value.Trim();
        if (key.Length is 0 or > 512 || key.Any(char.IsControl))
            throw new InvalidOperationException("Некорректный ключ API.");
        CloudSettings current = _cloud.Load();
        _cloud.SaveKey(current.Provider, current.Endpoint, key);
        string text = $"Ключ API сохранён для {current.Provider} ({current.Endpoint}).";
        if (_session != null)
        {
            if (_session.Mode == BrainModes.Cloud)
            {
                Reply switched = _session.ConfigureMode(BrainModes.Cloud);
                text += "\n" + switched.Text;
            }
            else
            {
                text += "\nПереключить режим: /mode Cloud";
            }
        }
        return text;
    }

    private string SetSearchProvider(string value)
    {
        if (_search == null) throw new InvalidOperationException("Поиск не подключён.");
        SearchSettings current = _search.Load();
        if (SearchProviders.NeedsEndpoint(value) && string.IsNullOrWhiteSpace(current.Endpoint))
            throw new InvalidOperationException(
                "Для searxng укажите endpoint: /config search searxng <https://...>");
        return FormatSavedSearch(_search.Save(value, SearchProviders.NeedsEndpoint(value) ? current.Endpoint : null));
    }

    private string SetSearchEndpoint(string value)
    {
        if (_search == null) throw new InvalidOperationException("Поиск не подключён.");
        SearchSettings current = _search.Load();
        if (!SearchProviders.NeedsEndpoint(current.Provider))
            throw new InvalidOperationException(
                "Сначала выберите /config set WebSearch:Provider searxng.");
        return FormatSavedSearch(_search.Save(current.Provider, value));
    }

    private static string FormatSavedSearch(SearchSettings settings) =>
        $"Настройки поиска сохранены.\nПровайдер: {settings.Provider}\nEndpoint: " +
        (string.IsNullOrWhiteSpace(settings.Endpoint) ? "(не требуется)" : settings.Endpoint);
}
