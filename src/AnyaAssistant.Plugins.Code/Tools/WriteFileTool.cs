using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class WriteFileTool : CodeToolBase
{
    private const int MaxContentCharacters = 1_000_000;

    public WriteFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => "code.write_file";
    public override string Description => "Creates or updates a UTF-8 text file inside the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative file path."},"content":{"type":"string"},"overwrite":{"type":"boolean","default":false}},"required":["path","content"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var path = ResolvePath(GetString(document.RootElement, "path"));
        var content = GetString(document.RootElement, "content");
        var overwrite = GetBoolean(document.RootElement, "overwrite");

        if (content.Length > MaxContentCharacters)
            throw new ArgumentException("Content exceeds the 1,000,000 character limit.");

        if (File.Exists(path) && !overwrite)
            throw new IOException("The file already exists. Set overwrite=true to replace it.");

        var parent = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("Unable to determine the destination directory.");
        Directory.CreateDirectory(parent);

        await File.WriteAllTextAsync(path, content, cancellationToken);
        return ToJson(new
        {
            success = true,
            path = Path.GetRelativePath(parent, path).Replace('\\', '/'),
            charactersWritten = content.Length
        });
    }
}
