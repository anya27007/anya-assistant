namespace AnyaAssistant.Abstractions.Enums;

/// <summary>
/// Решение системы о возможности выполнения действия.
/// </summary>
public enum PermissionDecision
{
    /// <summary>
    /// Действие разрешено.
    /// </summary>
    Allow,

    /// <summary>
    /// Действие запрещено.
    /// </summary>
    Deny,

    /// <summary>
    /// Требуется подтверждение пользователя.
    /// </summary>
    RequireConfirmation
}
