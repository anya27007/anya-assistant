// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Контекст выполнения команды чата.
/// </summary>
/// <param name="Host">Действия окна чата.</param>
/// <param name="Commands">Все зарегистрированные команды чата.</param>
internal sealed record ChatCommandContext (
    IChatCommandHost Host,
    IReadOnlyList<IChatCommand> Commands,
    string Arguments = "");

/// <summary>
/// Команда чата, которая вводится в поле ввода с префиксом <c>/</c>.
/// </summary>
internal interface IChatCommand
{
    /// <summary>Имя команды вместе с префиксом, например <c>/clear</c>.</summary>
    string Name { get; }

    /// <summary>Короткое описание для подсказки в выпадающем меню и справки.</summary>
    string Description { get; }

    /// <summary>
    /// Команда обрабатывается ChatSession через backend, а не локально в CLI.
    /// Нужна для подсказок и /help без перехвата подтверждений и потока ввода.
    /// </summary>
    bool HandledByBackend => false;

    /// <summary>
    /// Выполняет команду.
    /// </summary>
    /// <param name="context">Контекст выполнения.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    ValueTask ExecuteAsync (ChatCommandContext context, CancellationToken cancellationToken);
}
