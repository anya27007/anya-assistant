using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class GetDateTimeTool : SystemToolBase
{
    public override string Name => "system.get_datetime";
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
