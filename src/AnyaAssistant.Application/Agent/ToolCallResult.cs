namespace AnyaAssistant.Application.Agent;

public sealed class ToolCallResult
{
    public string ToolName { get; init; } = string.Empty;

    public ToolCallStatus Status { get; init; }

    public string Result { get; init; } = string.Empty;

    public string Reason { get; init; } = string.Empty;

    public Guid? ConfirmationId { get; init; }
}
