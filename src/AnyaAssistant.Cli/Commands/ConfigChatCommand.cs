// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/config</c> — эффективные настройки в чате.</summary>
internal sealed class ConfigChatCommand : IChatCommand
{
    private readonly IConfiguration _configuration;
    private readonly CliSettings _settings;

    public ConfigChatCommand (IConfiguration configuration, CliSettings settings)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (settings);
        _configuration = configuration;
        _settings = settings;
    }

    public string Name => "/config";

    public string Description => "показать эффективные настройки";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (
        ChatCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        SortedDictionary<string, string> settings =
            CommandInfo.Settings (_configuration, _settings);

        context.Host.WriteSystemMessage (CommandInfo.FormatSettings (settings));
        return ValueTask.CompletedTask;
    }
}
