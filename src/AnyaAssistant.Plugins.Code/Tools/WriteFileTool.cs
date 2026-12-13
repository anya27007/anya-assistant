using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class WriteFileTool : CodeToolBase
{
    private const int MaxContentCharacters = 1_000_000;

    public WriteFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.WriteFile;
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
            throw new ArgumentException("Превышен предел в миллион символов.");

        if (File.Exists(path) && !overwrite)
            throw new IOException("Файл уже существует. Для замены задайте overwrite=true.");

        var parent = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("Не удалось определить каталог назначения.");
        using var lease = PinDirectory(parent, create: true);

        EnsureNoReparsePoint(parent);
        var temporary = Path.Combine(parent, Path.GetRandomFileName());
        var created = false;
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await output.WriteAsync(System.Text.Encoding.UTF8.GetBytes(content), cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            EnsureNoReparsePoint(path);
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            EnsureNoReparsePoint(parent);
            if (created) File.Delete(temporary);
        }
        return ToJson(new
        {
            success = true,
            path = Path.GetRelativePath(parent, path).Replace('\\', '/'),
            charactersWritten = content.Length
        });
    }
}
