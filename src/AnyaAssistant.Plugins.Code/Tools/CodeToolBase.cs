using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Code.Tools;

public abstract class CodeToolBase : ITool
{
    private readonly string _workspaceRoot;

    /// <param name="workspaceRoot">
    /// Корень рабочей области, уже проверенный хостом (WorkspaceManager).
    /// Папка должна существовать: инструмент её не создаёт.
    /// </param>
    protected CodeToolBase(string workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot))
            throw new ArgumentException("Workspace root cannot be empty.", nameof(workspaceRoot));

        _workspaceRoot = Path.GetFullPath(workspaceRoot);

        if (!Directory.Exists(_workspaceRoot))
            throw new DirectoryNotFoundException("The workspace root does not exist. Create it through the workspace manager.");
    }

    public abstract string Name { get; }
    public abstract string Description { get; }
    public abstract RiskLevel RiskLevel { get; }
    public abstract string ParametersJsonSchema { get; }

    public abstract Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default);

    protected string ResolvePath(string relativePath, bool allowWorkspaceRoot = false)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            if (allowWorkspaceRoot)
                return _workspaceRoot;

            throw new ArgumentException("A relative path is required.");
        }

        if (Path.IsPathRooted(relativePath))
            throw new UnauthorizedAccessException("Only paths relative to the workspace are allowed.");

        var fullPath = Path.GetFullPath(Path.Combine(_workspaceRoot, relativePath));
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var rootWithSeparator = _workspaceRoot.EndsWith(Path.DirectorySeparatorChar)
            ? _workspaceRoot
            : _workspaceRoot + Path.DirectorySeparatorChar;

        if (!fullPath.Equals(_workspaceRoot, comparison) &&
            !fullPath.StartsWith(rootWithSeparator, comparison))
            throw new UnauthorizedAccessException("The path is outside the workspace.");

        EnsureNoReparsePoint(fullPath);
        return fullPath;
    }

    protected static JsonDocument ParseArguments(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            throw new ArgumentException("Arguments must be a JSON object.");

        return JsonDocument.Parse(arguments);
    }

    protected static string GetString(JsonElement element, string name, string? defaultValue = null)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            if (defaultValue is not null)
                return defaultValue;

            throw new ArgumentException($"Missing required argument: {name}.");
        }

        if (value.ValueKind != JsonValueKind.String)
            throw new ArgumentException($"Argument '{name}' must be a string.");

        return value.GetString() ?? string.Empty;
    }

    protected static bool GetBoolean(JsonElement element, string name, bool defaultValue = false)
    {
        if (!element.TryGetProperty(name, out var value))
            return defaultValue;

        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new ArgumentException($"Argument '{name}' must be a boolean.");

        return value.GetBoolean();
    }

    protected static int GetInt32(JsonElement element, string name, int defaultValue)
    {
        if (!element.TryGetProperty(name, out var value))
            return defaultValue;

        if (!value.TryGetInt32(out var result))
            throw new ArgumentException($"Argument '{name}' must be an integer.");

        return result;
    }

    protected static string ToJson(object value) =>
        JsonSerializer.Serialize(value);

    private void EnsureNoReparsePoint(string fullPath)
    {
        var relative = Path.GetRelativePath(_workspaceRoot, fullPath);
        var current = _workspaceRoot;

        if (Directory.Exists(current) &&
            (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            throw new UnauthorizedAccessException("Workspace root cannot be a symbolic link.");

        if (relative == ".")
            return;

        foreach (var segment in relative.Split(
                     new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new UnauthorizedAccessException("Symbolic links and reparse points are not allowed.");
        }
    }
}
