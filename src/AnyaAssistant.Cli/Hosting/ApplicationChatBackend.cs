// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Ui;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Адаптер между интерфейсом чата и прикладным ядром Application.
/// Бизнес-логика, команды, профиль и история живут в едином ChatSession.
/// </summary>
internal sealed class ApplicationChatBackend : IChatBackend
{
    private readonly ChatSession? _session;
    private readonly AgentService? _agent;

    public ApplicationChatBackend(ChatSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    /// <summary>Совместимый адаптер для unit-тестов ядра агента.</summary>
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

        if (_session != null)
        {
            Reply reply = await _session.Ask(
                message,
                async prompt =>
                {
                    ChatConfirmationDecision decision = await confirmationHandler(
                        new ChatConfirmationRequest("", prompt, false), cancellationToken);
                    return decision.Confirmed;
                },
                cancellationToken);

            ChatToolActivity[] mapped = (reply.ToolCalls ?? [])
                .Select(result => new ChatToolActivity(result.ToolName, result.Status, result.Detail))
                .ToArray();

            return new ChatReply(
                reply.Text,
                mapped,
                reply.Text.StartsWith("Достигнут лимит итераций", StringComparison.Ordinal));
        }

        AgentResponse response = await _agent!.ProcessAsync(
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
