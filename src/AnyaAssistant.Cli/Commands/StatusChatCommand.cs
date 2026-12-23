// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/status</c> — состояние CLI и ядра в чате.</summary>
internal sealed class StatusChatCommand : IChatCommand
{
    private readonly AgentService _agent;
    private readonly IConfiguration _configuration;
    private readonly WorkspaceManager _workspaceManager;
    private readonly CliSettings _settings;

    public StatusChatCommand (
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

    public string Name => "/status";

    public string Description => "показать состояние CLI и ядра";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (
        ChatCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        StatusInfo status = CommandInfo.Status (
            _agent,
            _configuration,
            _workspaceManager,
            _settings);

        context.Host.WriteSystemMessage (CommandInfo.FormatStatus (status));
        return ValueTask.CompletedTask;
    }
}
