// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Ui;

/// <summary>
/// Результат вызова инструмента, который нужно показать пользователю.
/// </summary>
/// <param name="ToolName">Имя инструмента.</param>
/// <param name="Status">Статус из Application: Executed, Denied, Failed, NotFound.</param>
/// <param name="Detail">Результат или причина.</param>
internal sealed record ChatToolActivity(string ToolName, string Status, string Detail);

/// <summary>
/// Запрос подтверждения опасного действия.
/// </summary>
/// <param name="ToolName">Имя инструмента.</param>
/// <param name="Prompt">Что именно будет сделано.</param>
/// <param name="RequiresExplicitConfirmation">Нужно отдельное явное подтверждение.</param>
internal sealed record ChatConfirmationRequest(
    string ToolName,
    string Prompt,
    bool RequiresExplicitConfirmation);

/// <summary>
/// Решение пользователя по запросу подтверждения.
/// </summary>
/// <param name="Confirmed">Действие разрешено.</param>
/// <param name="Explicit">Пользователь дал отдельное явное подтверждение.</param>
internal sealed record ChatConfirmationDecision(bool Confirmed, bool Explicit);

/// <summary>
/// Интерфейсный обработчик подтверждения: хост решает, как спросить пользователя.
/// </summary>
internal delegate ValueTask<ChatConfirmationDecision> ChatConfirmationHandler(
    ChatConfirmationRequest request,
    CancellationToken cancellationToken);

/// <summary>
/// Структурированный ответ диалогового ядра.
/// </summary>
/// <param name="Text">Текст ответа Brain.</param>
/// <param name="ToolActivities">Вызовы инструментов и их итоговые статусы.</param>
/// <param name="IterationLimitReached">Цикл остановлен по лимиту итераций.</param>
internal sealed record ChatReply(
    string Text,
    IReadOnlyList<ChatToolActivity> ToolActivities,
    bool IterationLimitReached);

/// <summary>
/// Источник ответов для интерактивного чата.
/// Контракт не зависит от TUI-библиотеки и может использоваться
/// с SharpConsoleUI или другим пользовательским интерфейсом.
/// </summary>
internal interface IChatBackend
{
    /// <summary>
    /// Отправляет сообщение пользователя и возвращает структурированный ответ Anya.
    /// Подтверждения запрашиваются через <paramref name="confirmationHandler"/>.
    /// </summary>
    /// <param name="message">Текст сообщения.</param>
    /// <param name="confirmationHandler">Обработчик подтверждений опасных действий.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    ValueTask<ChatReply> SendAsync(
        string message,
        ChatConfirmationHandler confirmationHandler,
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
    public ValueTask<ChatReply> SendAsync(
        string message,
        ChatConfirmationHandler confirmationHandler,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new ChatReply(
            Message,
            Array.Empty<ChatToolActivity>(),
            IterationLimitReached: false));
    }
}
