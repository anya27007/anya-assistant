// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>config</c> — эффективные несекретные настройки.</summary>
internal sealed class ConfigCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly IConfiguration _configuration;
    private readonly CliSettings _settings;
    private readonly ICloudRuntime? _cloud;
    private readonly ISearchRuntime? _search;

    public ConfigCommand (
        IConfiguration configuration,
        CliSettings settings,
        ICloudRuntime? cloud = null,
        ISearchRuntime? search = null)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (settings);
        _configuration = configuration;
        _settings = settings;
        _cloud = cloud;
        _search = search;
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

        if (_cloud != null)
        {
            try
            {
                CloudSettings cloud = _cloud.Load ();
                settings["Brain:Cloud:Provider"] = cloud.Provider;
                settings["Brain:Cloud:Endpoint"] = cloud.Endpoint;
                settings["Brain:Cloud:Model"] = string.IsNullOrWhiteSpace (cloud.Model)
                    ? "(не задано)"
                    : cloud.Model;
                settings["Brain:Cloud:ApiKey"] = cloud.HasKey ? "[сохранён]" : "(не задан)";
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
                SearchSettings search = _search.Load ();
                settings["WebSearch:Provider"] = search.Provider;
                settings["WebSearch:Endpoint"] = string.IsNullOrWhiteSpace (search.Endpoint)
                    ? "(не требуется)"
                    : search.Endpoint;
            }
            catch (InvalidOperationException exception)
            {
                settings["WebSearch"] = exception.Message;
            }
        }

        JsonResult = new { settings };
        context.Out.WriteLine (CommandInfo.FormatSettings (settings));
        return ValueTask.FromResult (0);
    }
}
