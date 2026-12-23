using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Application.Permissions;

/// <summary>
/// Преобразует <see cref="RiskLevel"/> в решение политики безопасности.
/// Модель: Safe/Moderate — автоматически, Dangerous — подтверждение,
/// Critical — отдельное явное подтверждение. Повышение Moderate → Dangerous
/// (например, сетевой вызов после чтения локальных файлов) выполняет AgentService
/// до вызова классификатора, поэтому здесь уровни остаются стабильными.
/// </summary>
public sealed class RiskClassifier
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Экземплярный контракт классификатора для DI и будущих правил.")]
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
