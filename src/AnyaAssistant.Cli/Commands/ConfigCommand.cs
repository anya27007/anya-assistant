// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>config</c> — эффективные несекретные настройки.</summary>
internal sealed class ConfigCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly IConfiguration _configuration;
    private readonly CliSettings _settings;

    public ConfigCommand (IConfiguration configuration, CliSettings settings)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (settings);
        _configuration = configuration;
        _settings = settings;
    }

    public string Name => "config";

    public string Description => "показать эффективные настройки";

    public object? JsonResult { get; private set; }

    /// <inheritdoc />
    public ValueTask<int> ExecuteAsync (
        CliCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        JsonResult = null;

        if (context.Arguments.Count > 0)
        {
            context.Error.WriteLine ("Использование: anya-assistant config");
            return ValueTask.FromResult (2);
        }

        cancellationToken.ThrowIfCancellationRequested ();

        SortedDictionary<string, string> settings =
            CommandInfo.Settings (_configuration, _settings);

        JsonResult = new { settings };
        context.Out.WriteLine (CommandInfo.FormatSettings (settings));
        return ValueTask.FromResult (0);
    }
}
