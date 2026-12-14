// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда /exit — закрыть интерактивный CLI-чат.</summary>
internal sealed class ExitCommand : IChatCommand
{
    public string Name => "/exit";

    public string Description => "Закрыть chat";

    public ValueTask ExecuteAsync(ChatCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        context.Host.Close();
        return ValueTask.CompletedTask;
    }
}
