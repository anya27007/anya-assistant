using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class GetEnvironmentTool : SystemToolBase
{
    private static readonly string[] AllowedNames =
    {
        "OS",
        "PROCESSOR_ARCHITECTURE",
        "PROCESSOR_IDENTIFIER",
        "DOTNET_VERSION",
        "DOTNET_RUNNING_IN_CONTAINER"
    };

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.GetEnvironment;
    public override string Description => "Returns a fixed allowlist of non-secret environment values.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema => """{"type":"object","properties":{},"additionalProperties":false}""";

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var document = ParseArguments(arguments);

        if (document.RootElement.EnumerateObject().Any())
        {
            throw new ArgumentException("Этот инструмент не принимает параметры.");
        }

        var values = AllowedNames
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => new { name, value = Environment.GetEnvironmentVariable(name) })
            .Where(item => item.value is not null)
            .ToDictionary(item => item.name, item => item.value);

        return Task.FromResult(Serialize(values));
    }
}
