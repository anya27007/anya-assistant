// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Ui;

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Запрашивает подтверждение опасного действия в терминале.
/// Общий код для one-shot команд <c>ask</c> и <c>tool</c>.
/// </summary>
internal static class ConsoleConfirmation
{
    public static async ValueTask<ChatConfirmationDecision> ConfirmAsync (
        ChatConfirmationRequest request,
        CliSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (request);
        ArgumentNullException.ThrowIfNull (settings);

        string prompt = TerminalText.Sanitize (request.Prompt);

        if (settings.NonInteractive || Console.IsInputRedirected)
        {
            Console.Error.WriteLine (
                $"Требуется подтверждение: {prompt} Действие отклонено: нет интерактивного ввода.");
            return new ChatConfirmationDecision (Confirmed: false, Explicit: false);
        }

        Console.Error.WriteLine ();
        Console.Error.WriteLine (prompt);
        Console.Error.WriteLine (request.RequiresExplicitConfirmation
            ? "Введите yes, чтобы подтвердить, или no, чтобы отменить."
            : "Подтвердить действие? y — да, n — нет.");

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested ();
            Console.Error.Write ("> ");

            string? input = await Console.In.ReadLineAsync (cancellationToken);
            if (input is null)
            {
                return new ChatConfirmationDecision (Confirmed: false, Explicit: false);
            }

            string answer = input.Trim ();

            bool confirmed = answer.Equals ("y", StringComparison.OrdinalIgnoreCase)
                || answer.Equals ("yes", StringComparison.OrdinalIgnoreCase)
                || answer.Equals ("д", StringComparison.OrdinalIgnoreCase)
                || answer.Equals ("да", StringComparison.OrdinalIgnoreCase);

            bool denied = answer.Equals ("n", StringComparison.OrdinalIgnoreCase)
                || answer.Equals ("no", StringComparison.OrdinalIgnoreCase)
                || answer.Equals ("н", StringComparison.OrdinalIgnoreCase)
                || answer.Equals ("нет", StringComparison.OrdinalIgnoreCase);

            bool explicitlyConfirmed = answer.Equals ("yes", StringComparison.OrdinalIgnoreCase);

            if (request.RequiresExplicitConfirmation && confirmed && !explicitlyConfirmed)
            {
                Console.Error.WriteLine ("Для этого действия требуется явное подтверждение: введите yes.");
                continue;
            }

            if (!confirmed && !denied)
            {
                Console.Error.WriteLine (request.RequiresExplicitConfirmation
                    ? "Непонятный ответ. Введите yes или no."
                    : "Непонятный ответ. Введите y или n.");
                continue;
            }

            return new ChatConfirmationDecision (confirmed, explicitlyConfirmed);
        }
    }
}
