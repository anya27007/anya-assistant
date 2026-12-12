namespace AnyaAssistant.Abstractions.Models;

public sealed class ToolCallRequest
{
    public string ToolName { get; init; } = string.Empty;

    public string Arguments { get; init; } = "{}";
}
