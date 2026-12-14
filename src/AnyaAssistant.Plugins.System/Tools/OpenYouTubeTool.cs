using System.Diagnostics;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class OpenYouTubeTool : SystemToolBase, IConfirmationDescriber
{
    private const string Home = "https://www.youtube.com/";
    private readonly Action<string> _open;

    public OpenYouTubeTool() : this(url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }

    public OpenYouTubeTool(Action<string> open) => _open = open ?? throw new ArgumentNullException(nameof(open));

    public override string Name => ToolNames.OpenYouTube;
    public override string Description => "Открыть главную страницу YouTube в браузере по умолчанию.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema => """{"type":"object","properties":{},"additionalProperties":false}""";

    public string DescribeAction(string arguments)
    {
        using var document = ParseArguments(arguments);
        return $"Открыть YouTube в браузере?\n{Home}";
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);
        _open(Home);
        return Task.FromResult(Serialize(new { url = Home }));
    }
}
