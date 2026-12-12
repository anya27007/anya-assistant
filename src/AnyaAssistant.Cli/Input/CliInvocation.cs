// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Input;

/// <summary>
/// Действие, которое нужно выполнить CLI-хосту после разбора аргументов.
/// </summary>
internal enum CliAction
{
    /// <summary>Запустить интерактивный чат (TUI).</summary>
    Interactive,

    /// <summary>Показать справку.</summary>
    Help,

    /// <summary>Показать версию.</summary>
    Version,

    /// <summary>Выполнить одну CLI-команду.</summary>
    Command
}

/// <summary>
/// Результат разбора аргументов командной строки.
/// </summary>
/// <param name="Action">Действие CLI-хоста.</param>
/// <param name="CommandName">Имя команды для <see cref="CliAction.Command"/>.</param>
/// <param name="Arguments">Аргументы команды без её имени.</param>
/// <param name="Options">Распознанные глобальные опции.</param>
internal sealed record CliInvocation (
    CliAction Action,
    string? CommandName,
    IReadOnlyList<string> Arguments,
    CliOptions Options);
