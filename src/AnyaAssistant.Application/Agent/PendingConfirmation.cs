using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Agent;

internal sealed class PendingConfirmation
{
    public required DateTimeOffset Expires { get; init; }
    public required ITool Tool { get; init; }

    public required string Arguments { get; init; }

    public string Prompt { get; init; } = string.Empty;

    public bool RequiresExplicit { get; init; }

    /// <summary>
    /// Уровень риска с учётом повышения (например, сетевой вызов после чтения
    /// локальных файлов). Именно он проверяется при подтверждении.
    /// </summary>
    public RiskLevel EffectiveRisk { get; init; }

    public PreparedConfirmationAction? PreparedAction { get; init; }
}
