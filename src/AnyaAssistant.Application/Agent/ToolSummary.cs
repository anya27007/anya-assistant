namespace AnyaAssistant.Application.Agent;

using AnyaAssistant.Abstractions.Enums;

/// <summary>
/// Краткое описание зарегистрированного инструмента для хоста.
/// </summary>
/// <param name="Name">Имя инструмента.</param>
/// <param name="Description">Назначение инструмента.</param>
/// <param name="RiskLevel">Уровень риска.</param>
public sealed record ToolSummary(
    string Name,
    string Description,
    RiskLevel RiskLevel);
