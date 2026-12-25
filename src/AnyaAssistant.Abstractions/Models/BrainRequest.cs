namespace AnyaAssistant.Abstractions.Models;

public sealed class BrainRequest
{
    public IReadOnlyList<AnyaAssistant.Abstractions.Interfaces.Turn> History { get; init; } = [];
    public string Message { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string UserPreferences { get; init; } = string.Empty;

    /// <summary>Последняя итерация после вызовов инструментов. Нужен итоговый текст.</summary>
    public bool FinalAnswerOnly { get; init; }

    public IReadOnlyList<ToolDefinition> AvailableTools { get; init; }
        = Array.Empty<ToolDefinition>();

    /// <summary>Предыдущие вызовы инструментов в этом запросе. Пусто на первом шаге.</summary>
    public IReadOnlyList<ToolCallRequest> PreviousToolCalls { get; init; }
        = Array.Empty<ToolCallRequest>();

    /// <summary>Результаты предыдущих вызовов, в том же порядке.</summary>
    public IReadOnlyList<ToolResultInfo> ToolResults { get; init; }
        = Array.Empty<ToolResultInfo>();
}
