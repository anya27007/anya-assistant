namespace AnyaAssistant.Application.Agent;

public sealed class ToolCallResult
{
    public string ToolName { get; init; } = string.Empty;

    public ToolCallStatus Status { get; init; }

    public string Result { get; init; } = string.Empty;

    public string Reason { get; init; } = string.Empty;

    public Guid? ConfirmationId { get; init; }

    /// <summary>Текст для диалога подтверждения: что именно будет сделано.</summary>
    public string ConfirmationPrompt { get; init; } = string.Empty;

    /// <summary>Нужно отдельное явное подтверждение (уровень Critical).</summary>
    public bool RequiresExplicitConfirmation { get; init; }
}
