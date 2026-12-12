namespace AnyaAssistant.Application.Agent;

/// <summary>
/// Решение пользователя по запросу подтверждения инструмента.
/// </summary>
/// <param name="Confirmed">Действие разрешено.</param>
/// <param name="Explicit">
/// Отдельное явное подтверждение. Обязательно для действия уровня Critical.
/// </param>
public sealed record AgentConfirmation(bool Confirmed, bool Explicit = false);

/// <summary>
/// Запрашивает у пользователя решение по отложенному вызову инструмента.
/// Application не зависит от конкретного интерфейса: обработчик предоставляет хост.
/// </summary>
public delegate ValueTask<AgentConfirmation> AgentConfirmationHandler(
    ToolCallResult pending,
    CancellationToken cancellationToken);
