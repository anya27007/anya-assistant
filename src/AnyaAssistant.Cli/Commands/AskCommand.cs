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
            (request, token) => ConsoleConfirmation.ConfirmAsync(request, settings, token),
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

            context.Out.WriteLine(TerminalText.Sanitize ($"Инструмент «{activity.ToolName}»: {status}."));

            if (activity.ToolName == AnyaAssistant.Abstractions.Tools.ToolNames.WebSearch && activity.Status == "Executed")
                continue;
            string detail = TerminalText.Sanitize (activity.Detail?.Trim () ?? string.Empty);
            if (detail.Length > 0)
            {
                context.Out.WriteLine(detail);
            }
        }

        if (!string.IsNullOrWhiteSpace(reply.Text))
        {
            context.Out.WriteLine(TerminalMarkdown.Render(reply.Text, settings.UseColor));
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
}
