using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Application.Permissions;

public sealed class PermissionService : IPermissionService
{
    private readonly RiskClassifier _riskClassifier;

    public PermissionService(RiskClassifier riskClassifier)
    {
        ArgumentNullException.ThrowIfNull(riskClassifier);

        _riskClassifier = riskClassifier;
    }

    public PermissionResult CheckPermission(PermissionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ToolName))
        {
            return new PermissionResult
            {
                Decision = PermissionDecision.Deny,
                Reason = "Название инструмента не может быть пустым."
            };
        }

        var decision = _riskClassifier.Classify(request.RiskLevel);

        var reason = decision switch
        {
            PermissionDecision.Allow =>
                "Действие разрешено.",

            PermissionDecision.RequireConfirmation =>
                "Для выполнения действия требуется подтверждение пользователя.",

            PermissionDecision.RequireExplicitConfirmation =>
                "Для выполнения действия требуется отдельное явное подтверждение пользователя.",

            _ =>
                "Действие запрещено политикой безопасности."
        };

        return new PermissionResult
        {
            Decision = decision,
            Reason = reason
        };
    }
}
