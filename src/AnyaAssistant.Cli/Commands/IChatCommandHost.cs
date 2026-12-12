// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Действия окна чата, которые могут вызывать команды.
/// </summary>
internal interface IChatCommandHost
{
    /// <summary>Очищает историю сообщений.</summary>
    void ClearHistory ();

    /// <summary>Закрывает чат.</summary>
    void Close ();

    /// <summary>
    /// Добавляет в историю системное сообщение.
    /// </summary>
    /// <param name="text">Текст сообщения.</param>
    void WriteSystemMessage (string text);
}
