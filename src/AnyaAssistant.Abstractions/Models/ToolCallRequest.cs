namespace AnyaAssistant.Abstractions.Models;

public sealed class ToolCallRequest
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CallId { get; init; }

    public string ToolName { get; init; } = string.Empty;

    public string Arguments { get; init; } = "{}";
}
