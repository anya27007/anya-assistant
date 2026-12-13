using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class GetDateTimeTool : SystemToolBase
{
    public override string Name => ToolNames.GetDateTime;
    public override string Description => "Returns the current local and UTC date and time.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema => """{"type":"object","properties":{},"additionalProperties":false}""";

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);

        var now = DateTimeOffset.Now;
        return Task.FromResult(Serialize(new
        {
            local = now.ToString("O"),
            utc = now.ToUniversalTime().ToString("O"),
            timeZone = TimeZoneInfo.Local.Id
        }));
    }
}
