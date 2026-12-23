// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/tools</c> — список инструментов в чате.</summary>
internal sealed class ToolsChatCommand : IChatCommand
{
    private readonly AgentService _agent;

    public ToolsChatCommand (AgentService agent)
    {
        ArgumentNullException.ThrowIfNull (agent);
        _agent = agent;
    }

    public string Name => "/tools";

    public string Description => "показать доступные инструменты";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (
        ChatCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        context.Host.WriteSystemMessage (
            CommandInfo.FormatTools (_agent.GetTools ()));

        return ValueTask.CompletedTask;
    }
}
