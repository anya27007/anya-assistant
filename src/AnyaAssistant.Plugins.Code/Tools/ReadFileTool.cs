using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class ReadFileTool : CodeToolBase
{
    private const long MaxFileBytes = 1_048_576;

    public ReadFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => "code.read_file";
    public override string Description => "Reads a UTF-8 text file from the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative file path."}},"required":["path"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var path = ResolvePath(GetString(document.RootElement, "path"));

        if (!File.Exists(path))
            throw new FileNotFoundException("The requested file does not exist.");

        var info = new FileInfo(path);
        if (info.Length > MaxFileBytes)
            throw new InvalidOperationException("The file is larger than the 1 MiB reading limit.");

        var content = await File.ReadAllTextAsync(path, cancellationToken);
        return ToJson(new { path = Path.GetFileName(path), content });
    }
}
