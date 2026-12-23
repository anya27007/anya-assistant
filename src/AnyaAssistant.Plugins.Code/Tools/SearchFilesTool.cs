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

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.SearchFiles;
    public override string Description => "Searches text files in the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"query":{"type":"string","minLength":1},"path":{"type":"string","description":"Optional workspace-relative directory."},"filePattern":{"type":"string","default":"*"},"maxResults":{"type":"integer","minimum":1,"maximum":100,"default":50}},"required":["query"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var query = GetString(document.RootElement, "query");
        if (string.IsNullOrWhiteSpace(query))
            throw new ArgumentException("Введите поисковый запрос.");

        var relativeDirectory = GetString(document.RootElement, "path", string.Empty);
        var directory = ResolvePath(relativeDirectory, allowWorkspaceRoot: true);
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("Каталог не найден.");

        var pattern = GetString(document.RootElement, "filePattern", "*");
        if (pattern.IndexOfAny(['/', '\\', ':']) >= 0)
            throw new ArgumentException("Маска должна содержать только имя файла.");
        var maxResults = Math.Clamp(GetInt32(document.RootElement, "maxResults", 50), 1, MaxResults);
        var matches = new List<object>();

        foreach (var file in Walk(directory, true, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relative = Path.GetRelativePath(directory, file);
            if (!System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileName(file))
                || Directory.Exists(file) || !TextExtensions.Contains(Path.GetExtension(file)))
                continue;

            using var stream = OpenVerified(file);
            if (stream.Length > MaxFileBytes)
                continue;

            using var reader = new StreamReader(stream);
            var index = 0;
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                index++;
                if (!line.Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;

                matches.Add(new
                {
                    path = relative.Replace('\\', '/'),
                    line = index,
                    text = line.Length > 500 ? line[..500] : line
                });

                if (matches.Count >= maxResults)
                    return ToJson(new { matches, truncated = true });
            }
        }

        return ToJson(new { matches, truncated = false });
    }
}
