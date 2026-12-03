using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Abstractions.Models;

/// <summary>
/// Результат проверки разрешения на выполнение действия.
/// </summary>
public sealed class PermissionResult
{
    /// <summary>
    /// Принятое решение.
    /// </summary>
    public required PermissionDecision Decision { get; init; }

    /// <summary>
    /// Причина принятого решения.
    /// </summary>
    public required string Reason { get; init; }
}
