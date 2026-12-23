namespace AnyaAssistant.Application.Agent;

public sealed class AgentOptions
{
    public const int DefaultMaxIterations = 5;

    /// <summary>Максимум обращений к Brain за один запрос пользователя.</summary>
    public int MaxIterations { get; init; } = DefaultMaxIterations;

    /// <summary>
    /// Предельное время выполнения одного инструмента. По истечении вызов
    /// завершается как Failed, чтобы зависший плагин не блокировал агента.
    /// </summary>
    public TimeSpan ToolExecutionTimeout { get; init; } = TimeSpan.FromSeconds(60);
}
