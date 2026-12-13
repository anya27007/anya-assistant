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
            throw new ArgumentException("Укажите корень рабочей области.", nameof(workspaceRoot));

        _workspaceRoot = Path.GetFullPath(workspaceRoot);

        if (!Directory.Exists(_workspaceRoot))
            throw new DirectoryNotFoundException("Каталог рабочей области не существует. Создайте его через менеджер рабочих областей.");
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
            {
                EnsureNoReparsePoint(_workspaceRoot);
                return _workspaceRoot;
            }

            throw new ArgumentException("Укажите относительный путь.");
        }

        if (Path.IsPathRooted(relativePath) || relativePath.Contains(':'))
            throw new UnauthorizedAccessException("Укажите путь относительно рабочей области.");

        var fullPath = Path.GetFullPath(Path.Combine(_workspaceRoot, relativePath));
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var rootWithSeparator = _workspaceRoot.EndsWith(Path.DirectorySeparatorChar)
            ? _workspaceRoot
            : _workspaceRoot + Path.DirectorySeparatorChar;

        if (!fullPath.Equals(_workspaceRoot, comparison) &&
            !fullPath.StartsWith(rootWithSeparator, comparison))
            throw new UnauthorizedAccessException("Путь находится вне рабочей области.");

        EnsureNoReparsePoint(fullPath);
        return fullPath;
    }

    protected JsonDocument ParseArguments(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            throw new ArgumentException("Аргументы должны быть объектом JSON.");

        return AnyaAssistant.Abstractions.Tools.ToolArguments.Parse(arguments, ParametersJsonSchema);
    }

    protected static string GetString(JsonElement element, string name, string? defaultValue = null)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            if (defaultValue is not null)
                return defaultValue;

            throw new ArgumentException($"Отсутствует обязательный аргумент «{name}».");
        }

        if (value.ValueKind != JsonValueKind.String)
            throw new ArgumentException($"Аргумент «{name}» должен быть строкой.");

        return value.GetString() ?? string.Empty;
    }

    protected static bool GetBoolean(JsonElement element, string name, bool defaultValue = false)
    {
        if (!element.TryGetProperty(name, out var value))
            return defaultValue;

        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new ArgumentException($"Аргумент «{name}» должен быть логическим значением.");

        return value.GetBoolean();
    }

    protected static int GetInt32(JsonElement element, string name, int defaultValue)
    {
        if (!element.TryGetProperty(name, out var value))
            return defaultValue;

        if (!value.TryGetInt32(out var result))
            throw new ArgumentException($"Аргумент «{name}» должен быть целым числом.");

        return result;
    }

    protected static string ToJson(object value) =>
        JsonSerializer.Serialize(value);

    protected IDisposable PinDirectory(string path, bool create = false) =>
        new DirectoryLease(_workspaceRoot, path, create);

    protected IEnumerable<string> Walk(string directory, bool recursive, CancellationToken token, int depth = 0)
    {
        using var lease = PinDirectory(directory);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory, "*", options))
        {
            token.ThrowIfCancellationRequested();
            if (Path.GetFileName(entry) is ".git" or "bin" or "obj") continue;
            yield return entry;
            if (recursive && depth < 64 && Directory.Exists(entry))
                foreach (var child in Walk(entry, true, token, depth + 1))
                    yield return child;
        }
    }

    // Проверяем фактически открытый файл до первого чтения.
    protected FileStream OpenVerified(string path)
    {
        EnsureNoReparsePoint(path);
        var stream = File.OpenRead(path);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var buffer = new System.Text.StringBuilder(32768);
                var length = GetFinalPathNameByHandleW(stream.SafeFileHandle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0 || length >= buffer.Capacity ||
                    !string.Equals(buffer.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("Путь открытого файла изменился.");
            }
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        System.Text.StringBuilder path, uint length, uint flags);

    protected void EnsureNoReparsePoint(string fullPath)
    {
        var relative = Path.GetRelativePath(_workspaceRoot, fullPath);
        var current = _workspaceRoot;

        if (Directory.Exists(current) &&
            (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            throw new UnauthorizedAccessException("Корень рабочей области не может быть ссылкой.");

        if (relative == ".")
            return;

        foreach (var segment in relative.Split(
                     new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new UnauthorizedAccessException("Символические ссылки и точки повторной обработки запрещены.");
        }
    }
}
