namespace AnyaAssistant.Application.Agent;

public sealed class AgentResponse
{
    /// <summary>Текст последнего ответа Brain.</summary>
    public string BrainText { get; init; } = string.Empty;

    /// <summary>Все вызовы инструментов за запрос, в порядке выполнения.</summary>
    public IReadOnlyList<ToolCallResult> ToolCalls { get; init; }
        = Array.Empty<ToolCallResult>();

    /// <summary>Сколько раз вызывался Brain.</summary>
    public int Iterations { get; init; }

    /// <summary>Цикл остановлен по лимиту итераций, а не ответом Brain.</summary>
    public bool IterationLimitReached { get; init; }
}
