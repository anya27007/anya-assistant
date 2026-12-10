using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class OpenAppTool : SystemToolBase
{
    private readonly IReadOnlyDictionary<string, string> _allowedApplications;
    private readonly IApplicationLauncher _launcher;

    public OpenAppTool(IReadOnlyDictionary<string, string> allowedApplications, IApplicationLauncher? launcher = null)
    {
        ArgumentNullException.ThrowIfNull(allowedApplications);
        _allowedApplications = new Dictionary<string, string>(allowedApplications, StringComparer.OrdinalIgnoreCase);
        _launcher = launcher ?? new ProcessApplicationLauncher();
    }

    public override string Name => "system.open_app";
    public override string Description => "Opens an application by a host-configured allowlisted alias. No command or arguments are accepted.";
    public override RiskLevel RiskLevel => RiskLevel.Medium;
    public override string ParametersJsonSchema => """{"type":"object","properties":{"application":{"type":"string","minLength":1,"maxLength":64}},"required":["application"],"additionalProperties":false}""";

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);

        if (!document.RootElement.TryGetProperty("application", out var element) ||
            element.ValueKind != global::System.Text.Json.JsonValueKind.String)
            throw new ArgumentException("A valid application alias is required.", nameof(arguments));

        var alias = element.GetString();
        if (string.IsNullOrWhiteSpace(alias) || alias.Length > 64)
            throw new ArgumentException("Application alias must contain 1 to 64 characters.", nameof(arguments));

        if (!_allowedApplications.TryGetValue(alias, out var path) ||
            string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("The requested application is not in the allowed application list.", nameof(arguments));

        cancellationToken.ThrowIfCancellationRequested();
        _launcher.Launch(path);
        return Task.FromResult(Serialize(new { opened = true, application = alias }));
    }
}
