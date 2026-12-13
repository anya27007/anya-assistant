using System.Runtime.InteropServices;
using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class GetSystemInfoTool : SystemToolBase
{
    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.GetSystemInfo;
    public override string Description => "Returns basic operating system and runtime information.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema => """{"type":"object","properties":{},"additionalProperties":false}""";

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);

        return Task.FromResult(Serialize(new
        {
            operatingSystem = RuntimeInformation.OSDescription,
            osArchitecture = RuntimeInformation.OSArchitecture.ToString(),
            processArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            framework = RuntimeInformation.FrameworkDescription,
            processorCount = Environment.ProcessorCount
        }));
    }
}
