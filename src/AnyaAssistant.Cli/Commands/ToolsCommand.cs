// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>tools</c> — список зарегистрированных инструментов.</summary>
internal sealed class ToolsCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly AgentService _agent;

    public ToolsCommand (AgentService agent)
    {
        ArgumentNullException.ThrowIfNull (agent);
        _agent = agent;
    }

    public string Name => "tools";

    public string Description => "показать доступные инструменты";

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
            context.Error.WriteLine ("Использование: anya-assistant tools");
            return ValueTask.FromResult (2);
        }

        cancellationToken.ThrowIfCancellationRequested ();

        IReadOnlyList<ToolSummary> tools = _agent.GetTools ();

        JsonResult = new
        {
            tools = tools.Select (tool => new
            {
                name = tool.Name,
                description = tool.Description,
                risk = tool.RiskLevel.ToString ()
            })
        };

        context.Out.WriteLine (CommandInfo.FormatTools (tools));
        return ValueTask.FromResult (0);
    }
}
