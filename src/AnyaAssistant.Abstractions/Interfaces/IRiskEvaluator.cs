using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>
/// Инструмент, риск которого зависит от конкретных аргументов вызова.
/// Например, web.fetch с query-строкой передаёт данные наружу и требует подтверждения.
/// </summary>
public interface IRiskEvaluator
{
    /// <summary>Возвращает эффективный уровень риска для вызова с указанными аргументами.</summary>
    RiskLevel EffectiveRiskFor(string arguments);
}
