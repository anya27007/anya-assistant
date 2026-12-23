// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Итоговые настройки CLI-хоста с учётом аргументов, окружения,
/// appsettings.json и значений по умолчанию.
/// </summary>
/// <param name="UseColor">Можно ли использовать цветной вывод.</param>
/// <param name="Json">Результат и ошибки выводятся в JSON.</param>
/// <param name="NonInteractive">Интерактивный режим запрещён.</param>
/// <param name="DataDirectory">Каталог данных.</param>
/// <param name="LogLevel">Минимальный уровень логирования.</param>
internal sealed record CliSettings (
    bool UseColor,
    bool Json,
    bool NonInteractive,
    string DataDirectory,
    LogLevel LogLevel);
