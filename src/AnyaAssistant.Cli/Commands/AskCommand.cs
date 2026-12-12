// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Ui;

using Microsoft.Extensions.DependencyInjection;

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// One-shot команда <c>ask</c>: отправляет запрос прикладному ядру,
/// показывает вызовы инструментов и запрашивает подтверждения.
/// </summary>
internal sealed class AskCommand : ICliCommand, ICliCommandJsonResult
{
    public string Name => "ask";

    public string Description => "отправить один запрос прикладному ядру";

    /// <inheritdoc />
    public object? JsonResult { get; private set; }

    /// <inheritdoc />
    public async ValueTask<int> ExecuteAsync(
        CliCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        JsonResult = null;

        string message = string.Join(' ', context.Arguments).Trim();

        if (message.Length == 0)
        {
            context.Error.WriteLine("Использование: anya-assistant ask <текст запроса>");
            return 2;
        }

        IChatBackend backend = context.Services.GetRequiredService<IChatBackend>();
        CliSettings settings = context.Services.GetRequiredService<CliSettings>();

        ChatReply reply = await backend.SendAsync(
            message,
            (request, token) => ConfirmAsync(request, settings, token),
            cancellationToken);

        JsonResult = new
        {
            text = reply.Text,
            toolCalls = reply.ToolActivities.Select(activity => new
            {
                name = activity.ToolName,
                status = activity.Status,
                detail = activity.Detail
            }),
            iterationLimitReached = reply.IterationLimitReached
        };

        foreach (ChatToolActivity activity in reply.ToolActivities)
        {
            string status = activity.Status switch
            {
                "Executed" => "выполнено",
                "Denied" => "запрещено",
                "Failed" => "ошибка",
                "NotFound" => "инструмент не найден",
                "PendingConfirmation" => "ожидает подтверждения",
                _ => activity.Status
            };

            context.Out.WriteLine($"Инструмент «{activity.ToolName}»: {status}.");

            string detail = activity.Detail?.Trim() ?? string.Empty;
            if (detail.Length > 0)
            {
                context.Out.WriteLine(detail);
            }
        }

        if (!string.IsNullOrWhiteSpace(reply.Text))
        {
            context.Out.WriteLine(reply.Text);
        }

        if (reply.IterationLimitReached)
        {
            context.Error.WriteLine("Достигнут лимит итераций агента. Запрос остановлен.");
            return 1;
        }

        bool actionFailed = reply.ToolActivities.Any(activity =>
            activity.Status is "Denied" or "Failed" or "NotFound");

        if (actionFailed)
        {
            context.Error.WriteLine("Не все запрошенные действия выполнены.");
            return 1;
        }

        if (reply.ToolActivities.Any(activity => activity.Status == "PendingConfirmation"))
        {
            context.Error.WriteLine("Есть неподтверждённые действия. Они не выполнены.");
            return 1;
        }

        return 0;
    }

    private static async ValueTask<ChatConfirmationDecision> ConfirmAsync(
        ChatConfirmationRequest request,
        CliSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.NonInteractive || Console.IsInputRedirected)
        {
            Console.Error.WriteLine(
                $"Требуется подтверждение: {request.Prompt} Действие отклонено: нет интерактивного ввода.");
            return new ChatConfirmationDecision(Confirmed: false, Explicit: false);
        }

        Console.Error.WriteLine();
        Console.Error.WriteLine(request.Prompt);
        Console.Error.WriteLine(request.RequiresExplicitConfirmation
            ? "Введите yes, чтобы подтвердить, или no, чтобы отменить."
            : "Подтвердить действие? y — да, n — нет.");

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Console.Error.Write("> ");

            string? input = await Console.In.ReadLineAsync(cancellationToken);
            if (input is null)
            {
                return new ChatConfirmationDecision(Confirmed: false, Explicit: false);
            }

            string answer = input.Trim();

            bool confirmed = answer.Equals("y", StringComparison.OrdinalIgnoreCase)
                || answer.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || answer.Equals("д", StringComparison.OrdinalIgnoreCase)
                || answer.Equals("да", StringComparison.OrdinalIgnoreCase);

            bool denied = answer.Equals("n", StringComparison.OrdinalIgnoreCase)
                || answer.Equals("no", StringComparison.OrdinalIgnoreCase)
                || answer.Equals("н", StringComparison.OrdinalIgnoreCase)
                || answer.Equals("нет", StringComparison.OrdinalIgnoreCase);

            bool explicitlyConfirmed = answer.Equals("yes", StringComparison.OrdinalIgnoreCase);

            if (request.RequiresExplicitConfirmation && confirmed && !explicitlyConfirmed)
            {
                Console.Error.WriteLine("Для этого действия требуется явное подтверждение: введите yes.");
                continue;
            }

            if (!confirmed && !denied)
            {
                Console.Error.WriteLine(request.RequiresExplicitConfirmation
                    ? "Непонятный ответ. Введите yes или no."
                    : "Непонятный ответ. Введите y или n.");
                continue;
            }

            return new ChatConfirmationDecision(confirmed, explicitlyConfirmed);
        }
    }
}
