// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Cli.Ui;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Адаптер между интерфейсом чата и прикладным ядром Application.
/// CLI не работает с ToolRegistry или PermissionService напрямую.
/// </summary>
internal sealed class ApplicationChatBackend : IChatBackend
{
    private readonly AgentService _agent;

    /// <summary>
    /// Создаёт адаптер поверх Agent Orchestrator.
    /// </summary>
    /// <param name="agent">Прикладной агент.</param>
    public ApplicationChatBackend(AgentService agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        _agent = agent;
    }

    /// <inheritdoc />
    public async ValueTask<ChatReply> SendAsync(
        string message,
        ChatConfirmationHandler confirmationHandler,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(confirmationHandler);

        AgentResponse response = await _agent.ProcessAsync(
            message,
            async (pending, token) =>
            {
                ChatConfirmationDecision decision = await confirmationHandler(
                    new ChatConfirmationRequest(
                        pending.ToolName,
                        pending.ConfirmationPrompt,
                        pending.RequiresExplicitConfirmation),
                    token);

                return new AgentConfirmation(decision.Confirmed, decision.Explicit);
            },
            cancellationToken);

        ChatToolActivity[] activities = response.ToolCalls
            .Select(result => new ChatToolActivity(
                result.ToolName,
                result.Status.ToString(),
                result.Status == ToolCallStatus.Executed
                    ? result.Result
                    : result.Reason))
            .ToArray();

        return new ChatReply(
            response.BrainText,
            activities,
            response.IterationLimitReached);
    }
}
