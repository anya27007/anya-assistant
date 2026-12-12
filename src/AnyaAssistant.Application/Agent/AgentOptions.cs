namespace AnyaAssistant.Application.Agent;

public sealed class AgentOptions
{
    public const int DefaultMaxIterations = 5;

    /// <summary>Максимум обращений к Brain за один запрос пользователя.</summary>
    public int MaxIterations { get; init; } = DefaultMaxIterations;
}
