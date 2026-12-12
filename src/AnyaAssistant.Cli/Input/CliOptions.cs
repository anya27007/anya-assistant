// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Input;

/// <summary>
/// Глобальные опции CLI-хоста, разобранные из аргументов процесса.
/// </summary>
internal sealed class CliOptions
{
    /// <summary>Цветной вывод отключён опцией <c>--no-color</c>.</summary>
    public bool NoColor { get; set; }

    /// <summary>Результат и ошибки выводятся в JSON.</summary>
    public bool Json { get; set; }

    /// <summary>Файл конфигурации не читается.</summary>
    public bool NoConfig { get; set; }

    /// <summary>Путь к файлу конфигурации из <c>--config</c>.</summary>
    public string? ConfigPath { get; set; }

    /// <summary>Каталог данных из <c>--data-dir</c>.</summary>
    public string? DataDirectory { get; set; }

    /// <summary>
    /// Запрошенный уровень логирования: <c>--log-level</c>, <c>-v/--verbose</c>
    /// или <c>-q/--quiet</c>. Последняя опция побеждает.
    /// </summary>
    public string? RequestedLogLevel { get; set; }

    /// <summary>Интерактивный режим запрещён.</summary>
    public bool NonInteractive { get; set; }

    /// <summary>
    /// Действие, запрошенное глобальной опцией <c>--help</c> или <c>--version</c>.
    /// </summary>
    public CliAction? RequestedAction { get; set; }
}
