using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class ReadFileTool : CodeToolBase
{
    private const long MaxFileBytes = 1_048_576;

    public ReadFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.ReadFile;
    public override string Description => "Reads a UTF-8 text file from the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative file path."}},"required":["path"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var path = ResolvePath(GetString(document.RootElement, "path"));

        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден.");

        using var lease = PinDirectory(Path.GetDirectoryName(path)!);
        using var info = OpenVerified(path);
        if (info.Length > MaxFileBytes)
            throw new InvalidOperationException("Файл превышает ограничение в 1 МиБ.");

        using var reader = new StreamReader(info);
        var content = await reader.ReadToEndAsync(cancellationToken);
        return ToJson(new { path = Path.GetFileName(path), content });
    }
}
