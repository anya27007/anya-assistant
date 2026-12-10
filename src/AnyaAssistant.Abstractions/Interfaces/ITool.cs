using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface ITool
{
    string Name { get; }

    string Description { get; }

    RiskLevel RiskLevel { get; }

    string ParametersJsonSchema { get; }

    Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default);
}
