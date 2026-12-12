namespace AnyaAssistant.Application.Agent;

public sealed class AgentResponse
{
    public string BrainText { get; init; } = string.Empty;

    public IReadOnlyList<ToolCallResult> ToolCalls { get; init; }
        = Array.Empty<ToolCallResult>();
}
