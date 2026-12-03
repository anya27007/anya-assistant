namespace AnyaAssistant.Abstractions.Models;

/// <summary>
/// Запрос на проверку разрешения для выполнения действия.
/// </summary>
public sealed class PermissionRequest
{
    /// <summary>
    /// Название инструмента, который хочет вызвать Аня.
    /// </summary>
    public required string ToolName { get; init; }

    /// <summary>
    /// Уровень риска запрашиваемого действия.
    /// </summary>
    public required Enums.RiskLevel RiskLevel { get; init; }
}
