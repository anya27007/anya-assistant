// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/close</c> — закрывает чат.</summary>
internal sealed class CloseCommand : IChatCommand
{
    public string Name => "/close";

    public string Description => "закрыть чат";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (ChatCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        if (!string.IsNullOrWhiteSpace (context.Arguments))
        {
            context.Host.WriteSystemMessage ($"Команда {Name} не принимает аргументы.");
            return ValueTask.CompletedTask;
        }

        context.Host.Close ();
        return ValueTask.CompletedTask;
    }
}
