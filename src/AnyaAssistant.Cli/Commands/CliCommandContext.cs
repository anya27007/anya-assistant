// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Контекст выполнения CLI-команды: потоки вывода, DI-контейнер и аргументы.
/// </summary>
/// <param name="Out">Поток стандартного вывода.</param>
/// <param name="Error">Поток вывода ошибок.</param>
/// <param name="Services">Провайдер прикладных сервисов.</param>
/// <param name="Arguments">Аргументы команды без её имени.</param>
internal sealed record CliCommandContext (
    TextWriter Out,
    TextWriter Error,
    IServiceProvider Services,
    IReadOnlyList<string> Arguments);
