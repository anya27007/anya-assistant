namespace AnyaAssistant.Abstractions.Models;

/// <summary>Результат инструмента, который возвращается в Brain для следующего шага.</summary>
public sealed class ToolResultInfo
{
    public string ToolName { get; init; } = string.Empty;

    /// <summary>Executed, Denied, NotFound, Failed, PendingConfirmation.</summary>
    public string Status { get; init; } = string.Empty;

    public string Content { get; init; } = string.Empty;
}
