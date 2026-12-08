using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Application.Permissions;

public sealed class RiskClassifier
{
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
