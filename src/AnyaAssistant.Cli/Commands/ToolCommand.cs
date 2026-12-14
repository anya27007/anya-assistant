// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Ui;

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Команда <c>tool</c> — прямой вызов инструмента с проверкой разрешений
/// и подтверждением опасных действий.
/// </summary>
internal sealed class ToolCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly AgentService _agent;
    private readonly CliSettings _settings;

    public ToolCommand (AgentService agent, CliSettings settings)
    {
        ArgumentNullException.ThrowIfNull (agent);
        ArgumentNullException.ThrowIfNull (settings);
        _agent = agent;
        _settings = settings;
    }

    public string Name => "tool";

    public string Description => "вызвать инструмент: tool <имя> [json-аргументы]";

    public object? JsonResult { get; private set; }

    /// <inheritdoc />
    public async ValueTask<int> ExecuteAsync (
        CliCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        JsonResult = null;

        if (context.Arguments.Count == 0)
        {
            context.Error.WriteLine (
                "Использование: anya-assistant tool <имя> [json-аргументы]");
            return 2;
        }

        string toolName = context.Arguments[0];
        string arguments = context.Arguments.Count > 1
            ? string.Join (' ', context.Arguments.Skip (1))
            : "{}";

        ToolCallResult result = await _agent.ExecuteToolAsync (
            toolName,
            arguments,
            async (pending, token) =>
            {
                ChatConfirmationRequest request = new (
                    pending.ToolName,
                    pending.ConfirmationPrompt
                        ?? $"Выполнить инструмент «{pending.ToolName}»?",
                    pending.RequiresExplicitConfirmation);

                ChatConfirmationDecision decision =
                    await ConsoleConfirmation.ConfirmAsync (
                        request,
                        _settings,
                        token);

                return new AgentConfirmation (
                    decision.Confirmed,
                    decision.Explicit);
            },
            cancellationToken);

        JsonResult = new
        {
            tool = result.ToolName,
            status = result.Status.ToString (),
            result = result.Result,
            reason = result.Reason,
            requiresExplicitConfirmation = result.RequiresExplicitConfirmation
        };

        switch (result.Status)
        {
            case ToolCallStatus.Executed:
                if (!string.IsNullOrWhiteSpace (result.Result))
                {
                    context.Out.WriteLine (TerminalText.Sanitize (result.Result));
                }

                return 0;

            case ToolCallStatus.PendingConfirmation:
                context.Error.WriteLine (
                    "Для действия требуется подтверждение. Оно не выполнено.");
                return 1;

            default:
                context.Error.WriteLine (TerminalText.Sanitize (
                    string.IsNullOrWhiteSpace (result.Reason)
                        ? $"Инструмент «{result.ToolName}» не выполнен."
                        : result.Reason));
                return 1;
        }
    }
}
