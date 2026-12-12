namespace AnyaAssistant.Abstractions.Models;

public sealed class BrainResponse
{
    public string Text { get; init; } = string.Empty;

    public IReadOnlyList<ToolCallRequest> ToolCalls { get; init; }
        = Array.Empty<ToolCallRequest>();
}
