using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class ListFilesTool : CodeToolBase
{
    public ListFilesTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => "code.list_files";
    public override string Description => "Lists files and folders inside the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative directory; empty means workspace root."},"recursive":{"type":"boolean","default":false}},"additionalProperties":false}""";

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var path = GetString(document.RootElement, "path", string.Empty);
        var recursive = GetBoolean(document.RootElement, "recursive");
        var directory = ResolvePath(path, allowWorkspaceRoot: true);

        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("The requested directory does not exist.");

        var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var entries = Directory.EnumerateFileSystemEntries(directory, "*", option)
            .Where(entry => !HasExcludedSegment(Path.GetRelativePath(directory, entry)))
            .Take(500)
            .Select(entry => new
            {
                path = Path.GetRelativePath(directory, entry).Replace('\\', '/'),
                type = Directory.Exists(entry) ? "directory" : "file"
            })
            .ToArray();

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ToJson(new { entries, truncated = entries.Length == 500 }));
    }

    private static bool HasExcludedSegment(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => part is ".git" or "bin" or "obj");
}
