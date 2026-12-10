using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class SearchFilesTool : CodeToolBase
{
    private const int MaxResults = 100;
    private const long MaxFileBytes = 512 * 1024;
    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".sln", ".slnx", ".json", ".xml", ".txt", ".md",
        ".props", ".targets", ".yml", ".yaml", ".config", ".xaml", ".html",
        ".css", ".js", ".ts", ".cpp", ".h", ".hpp", ".c", ".cmake"
    };

    public SearchFilesTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => "code.search_files";
    public override string Description => "Searches text files in the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"query":{"type":"string","minLength":1},"path":{"type":"string","description":"Optional workspace-relative directory."},"filePattern":{"type":"string","default":"*"},"maxResults":{"type":"integer","minimum":1,"maximum":100,"default":50}},"required":["query"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var query = GetString(document.RootElement, "query");
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Search query cannot be empty.");

        var relativeDirectory = GetString(document.RootElement, "path", string.Empty);
        var directory = ResolvePath(relativeDirectory, allowWorkspaceRoot: true);
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("The requested directory does not exist.");

        var pattern = GetString(document.RootElement, "filePattern", "*");
        var maxResults = Math.Clamp(GetInt32(document.RootElement, "maxResults", 50), 1, MaxResults);
        var matches = new List<object>();

        foreach (var file in Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relative = Path.GetRelativePath(directory, file);
            if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part is ".git" or "bin" or "obj"))
                continue;

            if (!TextExtensions.Contains(Path.GetExtension(file)))
                continue;

            var info = new FileInfo(file);
            if (info.Length > MaxFileBytes)
                continue;

            var lines = await File.ReadAllLinesAsync(file, cancellationToken);
            for (var index = 0; index < lines.Length; index++)
            {
                if (!lines[index].Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;

                matches.Add(new
                {
                    path = relative.Replace('\\', '/'),
                    line = index + 1,
                    text = lines[index].Length > 500 ? lines[index][..500] : lines[index]
                });

                if (matches.Count >= maxResults)
                    return ToJson(new { matches, truncated = true });
            }
        }

        return ToJson(new { matches, truncated = false });
    }
}
