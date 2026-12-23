// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Тонкая обёртка /config: выводит настройки CLI и делегирует изменения ChatSettingsService.</summary>
internal sealed class ConfigChatCommand : IChatCommand
{
    private readonly IConfiguration _configuration;
    private readonly CliSettings _settings;
    private readonly ChatSettingsService _service;
    private readonly ChatSession? _session;

    public ConfigChatCommand(
        IConfiguration configuration,
        CliSettings settings,
        ChatSettingsService? service = null,
        ChatSession? session = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(settings);
        _configuration = configuration;
        _settings = settings;
        _service = service ?? new ChatSettingsService();
        _session = session;
    }

    public string Name => "/config";

    public string Description => "Показать или изменить настройки: /config, /config cloud, /config set-key, /config set <ключ> <значение>";

    public ValueTask ExecuteAsync(ChatCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        string args = context.Arguments.Trim();
        if (args.Length == 0 || args.Equals("show", StringComparison.OrdinalIgnoreCase))
        {
            context.Host.WriteSystemMessage(FormatSettings());
            return ValueTask.CompletedTask;
        }

        Reply reply = _service.Configure(
            args,
            _session?.Mode ?? BrainModes.CommandOnly,
            _session?.Model ?? string.Empty,
            mode => _session?.ConfigureMode(mode) ?? new Reply("Переключение режима недоступно в этом режиме.", []));
        context.Host.WriteSystemMessage(reply.Text);
        return ValueTask.CompletedTask;
    }

    private string FormatSettings()
    {
        SortedDictionary<string, string> settings = CommandInfo.Settings(_configuration, _settings);

        CloudSettings? cloud = _service.TryLoadCloud(out string? cloudError);
        if (cloudError != null)
        {
            settings["Brain:Cloud"] = cloudError;
        }
        else if (cloud != null)
        {
            settings["Brain:Cloud:Provider"] = cloud.Provider;
            settings["Brain:Cloud:Endpoint"] = cloud.Endpoint;
            settings["Brain:Cloud:Model"] = string.IsNullOrWhiteSpace(cloud.Model) ? "(не задана)" : cloud.Model;
            settings["Brain:Cloud:ApiKey"] = cloud.HasKey ? "[установлен]" : "(не задан)";
        }

        SearchSettings? search = _service.TryLoadSearch(out string? searchError);
        if (searchError != null)
        {
            settings["WebSearch"] = searchError;
        }
        else if (search != null)
        {
            settings["WebSearch:Provider"] = search.Provider;
            settings["WebSearch:Endpoint"] = string.IsNullOrWhiteSpace(search.Endpoint)
                ? "(не требуется)"
                : search.Endpoint;
        }

        return CommandInfo.FormatSettings(settings) +
               "\n\nКоманды: /config cloud <provider> <model> [endpoint]; /config set-key <ключ>; " +
               "/config search <duckduckgo|google|bing|searxng|custom|plugin.ID> [endpoint]; /config set <ключ> <значение>.";
    }
}
