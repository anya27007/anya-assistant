using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Application.Permissions;

/// <summary>
/// Определяет решение на основе уровня риска действия.
/// </summary>
public sealed class RiskClassifier
{
    /// <summary>
    /// Определяет решение для указанного уровня риска.
    /// </summary>
    public PermissionDecision Classify(RiskLevel riskLevel)
    {
        return riskLevel switch
        {
            RiskLevel.Low => PermissionDecision.Allow,
            RiskLevel.Medium => PermissionDecision.RequireConfirmation,
            RiskLevel.High => PermissionDecision.RequireConfirmation,
            RiskLevel.Critical => PermissionDecision.Deny,
            _ => PermissionDecision.Deny
        };
    }
}
