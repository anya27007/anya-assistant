namespace AnyaAssistant.Abstractions.Models;

public sealed class BrainRequest
{
    public string Message { get; init; } = string.Empty;

    public IReadOnlyList<ToolDefinition> AvailableTools { get; init; }
        = Array.Empty<ToolDefinition>();
}
