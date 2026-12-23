// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Фабрика команд чата по умолчанию.
/// </summary>
internal static class ChatCommands
{
    /// <summary>
    /// Возвращает стандартный набор команд чата.
    /// </summary>
    public static IReadOnlyList<IChatCommand> CreateDefault ()
        => [new ClearCommand (), new CloseCommand (), new HelpCommand ()];
}
