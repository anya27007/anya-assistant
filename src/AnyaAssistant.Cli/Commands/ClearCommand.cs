// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/clear</c> — очищает историю чата.</summary>
internal sealed class ClearCommand : IChatCommand
{
    public string Name => "/clear";

    public string Description => "очистить историю";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (ChatCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        context.Host.ClearHistory ();
        return ValueTask.CompletedTask;
    }
}
