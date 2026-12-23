namespace AnyaAssistant.Abstractions.Enums;

public enum PermissionDecision
{
    Allow,

    Deny,

    RequireConfirmation,

    /// <summary>Отдельное явное подтверждение (уровень Critical).</summary>
    RequireExplicitConfirmation
}
