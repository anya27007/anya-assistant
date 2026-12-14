using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using Microsoft.Win32.SafeHandles;

namespace AnyaAssistant.Plugins.Code.Tools;

public abstract class CodeToolBase : ITool
{
    private const string SensitiveMessage =
        "Секреты исключены из доступа: файлы и каталоги с ключами, паролями и учётными данными недоступны инструментам кода.";

    private static readonly HashSet<string> SensitiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pem", ".key", ".pfx", ".p12", ".kdbx", ".jks"
    };

    private static readonly HashSet<string> SensitiveSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ssh", ".aws", ".gnupg", ".azure"
    };

    private static readonly HashSet<string> SkippedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "bin", "obj", "node_modules", ".vs", "TestResults"
    };

    private readonly string _workspaceRoot;
    private string? _workspaceFinalPath;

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

    protected string WorkspaceRoot => _workspaceRoot;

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
        EnsureNotSensitive(fullPath);
        return fullPath;
    }

    /// <summary>Запрещает доступ к файлам с секретами по имени и к служебным каталогам.</summary>
    protected void EnsureNotSensitive(string fullPath)
    {
        if (IsSensitive(fullPath))
            throw new UnauthorizedAccessException(SensitiveMessage);
    }

    protected bool IsSensitive(string fullPath)
    {
        var relative = Path.GetRelativePath(_workspaceRoot, fullPath);
        if (relative == ".")
            return false;
        if (relative.StartsWith("..", StringComparison.Ordinal))
            return false;

        var segments = relative.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);

        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];

            if (SensitiveSegments.Contains(segment) || IsSensitiveName(segment))
                return true;

            if (segment.Equals(".config", StringComparison.OrdinalIgnoreCase) &&
                index + 1 < segments.Length &&
                segments[index + 1].Equals("gcloud", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsSensitiveName(string name)
    {
        if (name.Length == 0)
            return false;

        if (name.Equals(".env", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith(".env.", StringComparison.OrdinalIgnoreCase))
            return true;

        if (SensitiveExtensions.Contains(Path.GetExtension(name)))
            return true;

        if (name.StartsWith("id_rsa", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("id_dsa", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("id_ecdsa", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("id_ed25519", StringComparison.OrdinalIgnoreCase))
            return true;

        if (name.StartsWith("credentials", StringComparison.OrdinalIgnoreCase))
            return true;

        if (name.Equals("secrets", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("secrets.", StringComparison.OrdinalIgnoreCase))
            return true;

        return name.Equals(".git-credentials", StringComparison.OrdinalIgnoreCase) ||
               name.Equals(".npmrc", StringComparison.OrdinalIgnoreCase) ||
               name.Equals(".pypirc", StringComparison.OrdinalIgnoreCase);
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
        => WalkCore(directory, recursive, depth, LoadGitIgnoreChain(directory), token);

    private IEnumerable<string> WalkCore(
        string directory,
        bool recursive,
        int depth,
        List<GitIgnoreRule> rules,
        CancellationToken token)
    {
        using var lease = PinDirectory(directory);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory, "*", options))
        {
            token.ThrowIfCancellationRequested();

            if (SkippedNames.Contains(Path.GetFileName(entry)) || IsSensitive(entry) || IsIgnored(entry, rules))
                continue;

            yield return entry;

            if (recursive && depth < 64 && Directory.Exists(entry))
            {
                var childRules = new List<GitIgnoreRule>(rules);
                AddGitIgnoreRules(entry, childRules);
                foreach (var child in WalkCore(entry, true, depth + 1, childRules, token))
                    yield return child;
            }
        }
    }

    private List<GitIgnoreRule> LoadGitIgnoreChain(string directory)
    {
        var rules = new List<GitIgnoreRule>();
        AddGitIgnoreRules(_workspaceRoot, rules);

        var relative = Path.GetRelativePath(_workspaceRoot, directory);
        if (relative == ".")
            return rules;

        var current = _workspaceRoot;
        foreach (var segment in relative.Split(
                     new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == "..")
                break;

            current = Path.Combine(current, segment);
            if (Directory.Exists(current))
                AddGitIgnoreRules(current, rules);
        }

        return rules;
    }

    private static void AddGitIgnoreRules(string directory, List<GitIgnoreRule> rules)
    {
        var file = Path.Combine(directory, ".gitignore");
        if (!File.Exists(file))
            return;

        try
        {
            foreach (var line in File.ReadLines(file))
            {
                var rule = GitIgnoreRule.Parse(directory, line);
                if (rule is not null)
                    rules.Add(rule);
            }
        }
        catch (IOException)
        {
            // Повреждённый или недоступный .gitignore не должен ломать обход.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static bool IsIgnored(string entry, List<GitIgnoreRule> rules)
    {
        var isDirectory = Directory.Exists(entry);
        var ignored = false;

        foreach (var rule in rules)
        {
            if (rule.IsMatch(entry, isDirectory))
                ignored = !rule.Negated;
        }

        return ignored;
    }

    // Проверяем фактически открытый файл до первого чтения.
    protected FileStream OpenVerified(string path)
    {
        EnsureNoReparsePoint(path);
        EnsureNotSensitive(path);
        var stream = File.OpenRead(path);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var root = Path.TrimEndingDirectorySeparator(GetWorkspaceFinalPath());
                var actual = Path.TrimEndingDirectorySeparator(
                    NormalizeFinalPath(GetFinalPath(stream.SafeFileHandle)));

                if (!IsWithin(root, actual))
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

    private string GetWorkspaceFinalPath()
    {
        if (_workspaceFinalPath is not null)
            return _workspaceFinalPath;

        if (!OperatingSystem.IsWindows())
            return _workspaceFinalPath = _workspaceRoot;

        // FILE_FLAG_BACKUP_SEMANTICS (0x02000000) позволяет открыть дескриптор каталога.
        using var handle = File.OpenHandle(
            _workspaceRoot,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            (FileOptions)0x02000000);

        return _workspaceFinalPath = NormalizeFinalPath(GetFinalPath(handle));
    }

    internal static string NormalizeFinalPath(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[8..];

        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path[4..];

        return path;
    }

    private static bool IsWithin(string root, string candidate)
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (candidate.Equals(root, comparison))
            return true;

        var prefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        return candidate.StartsWith(prefix, comparison);
    }

    private static string GetFinalPath(SafeFileHandle handle)
    {
        var buffer = new StringBuilder(512);
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);

        if (length == 0)
            throw new IOException(
                "Не удалось получить итоговый путь файла.",
                new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));

        if (length >= buffer.Capacity)
        {
            buffer.EnsureCapacity((int)length + 1);
            length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);

            if (length == 0 || length >= buffer.Capacity)
                throw new IOException("Не удалось получить итоговый путь файла.");
        }

        return buffer.ToString(0, (int)length);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1838:Avoid 'StringBuilder' parameters for P/Invokes",
        Justification = "Стандартный шаблон вызова GetFinalPathNameByHandleW с переиспользуемым StringBuilder.")]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,
        StringBuilder path, uint length, uint flags);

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

    /// <summary>Атомарно записывает UTF-8 через временный файл, не проходя через ссылки.</summary>
    protected async Task WriteAtomicAsync(
        string path,
        string content,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        var parent = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("Не удалось определить каталог назначения.");
        using var lease = PinDirectory(parent, create: true);

        EnsureNoReparsePoint(parent);
        EnsureNotSensitive(path);

        var temporary = Path.Combine(parent, Path.GetRandomFileName());
        var created = false;
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await output.WriteAsync(Encoding.UTF8.GetBytes(content), cancellationToken);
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
    }

    private sealed class GitIgnoreRule
    {
        private readonly string _baseDirectory;
        private readonly Regex _regex;
        private readonly bool _directoryOnly;
        private readonly bool _hasSlash;

        private GitIgnoreRule(
            string baseDirectory,
            Regex regex,
            bool directoryOnly,
            bool hasSlash,
            bool negated)
        {
            _baseDirectory = baseDirectory;
            _regex = regex;
            _directoryOnly = directoryOnly;
            _hasSlash = hasSlash;
            Negated = negated;
        }

        public bool Negated { get; }

        public static GitIgnoreRule? Parse(string baseDirectory, string line)
        {
            var value = line.Trim();
            if (value.Length == 0 || value[0] == '#')
                return null;

            var negated = value[0] == '!';
            if (negated)
                value = value[1..].TrimStart();

            if (value.Length == 0)
                return null;

            var directoryOnly = value.EndsWith('/');
            if (directoryOnly)
                value = value.TrimEnd('/');

            if (value.Length == 0)
                return null;

            var hasSlash = value.Contains('/');
            if (value.StartsWith('/'))
            {
                value = value[1..];
                hasSlash = true;
            }

            if (value.Length == 0)
                return null;

            var regex = new Regex(
                GlobToRegex(value),
                RegexOptions.CultureInvariant | RegexOptions.Compiled);

            return new GitIgnoreRule(baseDirectory, regex, directoryOnly, hasSlash, negated);
        }

        public bool IsMatch(string fullPath, bool isDirectory)
        {
            if (_directoryOnly && !isDirectory)
                return false;

            var relative = Path.GetRelativePath(_baseDirectory, fullPath).Replace('\\', '/');
            if (relative == "." || relative.StartsWith("../", StringComparison.Ordinal))
                return false;

            var candidate = _hasSlash ? relative : Path.GetFileName(fullPath);
            return _regex.IsMatch(candidate);
        }

        private static string GlobToRegex(string pattern)
        {
            var builder = new StringBuilder("^");

            for (var index = 0; index < pattern.Length; index++)
            {
                var character = pattern[index];

                if (character == '*')
                {
                    if (index + 1 < pattern.Length && pattern[index + 1] == '*')
                    {
                        index++;
                        if (index + 1 < pattern.Length && pattern[index + 1] == '/')
                        {
                            builder.Append("(?:.*/)?");
                            index++;
                        }
                        else
                        {
                            builder.Append(".*");
                        }
                    }
                    else
                    {
                        builder.Append("[^/]*");
                    }
                }
                else if (character == '?')
                {
                    builder.Append("[^/]");
                }
                else
                {
                    builder.Append(Regex.Escape(character.ToString()));
                }
            }

            builder.Append('$');
            return builder.ToString();
        }
    }
}
