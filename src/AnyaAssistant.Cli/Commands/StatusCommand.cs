// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>status</c> — состояние CLI и прикладного ядра.</summary>
internal sealed class StatusCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly AgentService _agent;
    private readonly IConfiguration _configuration;
    private readonly WorkspaceManager _workspaceManager;
    private readonly CliSettings _settings;

    public StatusCommand (
        AgentService agent,
        IConfiguration configuration,
        WorkspaceManager workspaceManager,
        CliSettings settings)
    {
        ArgumentNullException.ThrowIfNull (agent);
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (workspaceManager);
        ArgumentNullException.ThrowIfNull (settings);
        _agent = agent;
        _configuration = configuration;
        _workspaceManager = workspaceManager;
        _settings = settings;
    }

    public string Name => "status";

    public string Description => "показать состояние CLI и ядра";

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
            context.Error.WriteLine ("Использование: anya-assistant status");
            return ValueTask.FromResult (2);
        }

        cancellationToken.ThrowIfCancellationRequested ();

        StatusInfo status = CommandInfo.Status (
            _agent,
            _configuration,
            _workspaceManager,
            _settings);

        JsonResult = new
        {
            version = status.Version,
            brain = status.BrainProvider,
            workspace = status.WorkspaceRoot,
            toolCount = status.ToolCount,
            dataDirectory = status.DataDirectory,
            logLevel = status.LogLevel,
            json = status.Json,
            nonInteractive = status.NonInteractive,
            useColor = status.UseColor
        };

        context.Out.WriteLine (CommandInfo.FormatStatus (status));
        return ValueTask.FromResult (0);
    }
}
