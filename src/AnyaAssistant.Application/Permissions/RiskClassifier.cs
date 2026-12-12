using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Application.Permissions;

public sealed class RiskClassifier
{
    public PermissionDecision Classify(RiskLevel riskLevel)
    {
        return riskLevel switch
        {
            RiskLevel.Safe => PermissionDecision.Allow,
            RiskLevel.Moderate => PermissionDecision.Allow,
            RiskLevel.Dangerous => PermissionDecision.RequireConfirmation,
            RiskLevel.Critical => PermissionDecision.RequireExplicitConfirmation,
            _ => PermissionDecision.Deny
        };
    }
}
