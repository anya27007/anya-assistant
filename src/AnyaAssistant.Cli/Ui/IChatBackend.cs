// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Ui;

/// <summary>
/// Источник ответов для интерактивного чата.
/// Контракт не зависит от TUI-библиотеки и может использоваться
/// с SharpConsoleUI или другим пользовательским интерфейсом.
/// </summary>
internal interface IChatBackend
{
    /// <summary>
    /// Отправляет сообщение пользователя и возвращает ответ Anya.
    /// </summary>
    /// <param name="message">Текст сообщения.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    ValueTask<string> SendAsync(
        string message,
        CancellationToken cancellationToken);
}

/// <summary>
/// Заглушка на время, пока диалоговое ядро ещё не подключено к CLI.
/// Честно сообщает об этом вместо имитации содержательного ответа.
/// </summary>
internal sealed class UnavailableChatBackend : IChatBackend
{
    /// <summary>Текст, который получает пользователь.</summary>
    public const string Message =
        "Диалоговое ядро ещё не подключено: проект Application пока не реализован.";

    /// <inheritdoc />
    public ValueTask<string> SendAsync(
        string message,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Message);
    }
}
