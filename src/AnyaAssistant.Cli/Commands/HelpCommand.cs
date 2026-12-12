// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/help</c> — показывает список команд чата с описаниями.</summary>
internal sealed class HelpCommand : IChatCommand
{
    public string Name => "/help";

    public string Description => "показать список команд";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (ChatCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        StringBuilder builder = new ();
        builder.AppendLine ("Доступные команды:");

        foreach (IChatCommand command in context.Commands)
        {
            builder.AppendLine ($"  {command.Name}  {command.Description}");
        }

        context.Host.WriteSystemMessage (builder.ToString ().TrimEnd ());
        return ValueTask.CompletedTask;
    }
}
