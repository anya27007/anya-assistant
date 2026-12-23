using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>
/// Ищет программы в папках установки: Program Files, ProgramData и т.п.
/// Смотрит подпапки первого уровня и один уровень вглубь. Берёт .exe, имя которого
/// связано с именем папки, или единственный подходящий .exe.
/// </summary>
public sealed class FolderApplicationSource : IApplicationSource
{
    private static readonly string[] SkippedFolders =
    [
        "Common Files", "WindowsApps", "ModifiableWindowsApps", "Windows Defender",
        "Windows NT", "Windows Mail", "Windows Photo Viewer", "Reference Assemblies",
        "dotnet", "MSBuild", "Package Cache", "Microsoft", "Packages", "Temp"
    ];

    private static readonly string[] JunkExeMarkers =
    [
        "unins", "uninstall", "setup", "install", "update", "crash", "report",
        "helper", "redist", "vcredist", "elevate", "service", "notification"
    ];

    private readonly IReadOnlyList<string> _roots;
    private readonly string _sourceName;

    public FolderApplicationSource(IEnumerable<string> roots, string sourceName = "ProgramFiles")
    {
        ArgumentNullException.ThrowIfNull(roots);
        _roots = roots.Where(r => !string.IsNullOrWhiteSpace(r)).ToArray();
        _sourceName = sourceName;
    }

    public int Priority => 10;

    public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        foreach (var root in _roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var folder in Directory.EnumerateDirectories(root, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var folderName = Path.GetFileName(folder);

                if (SkippedFolders.Contains(folderName, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var app in ScanFolder(folder, folderName, options, _sourceName))
                {
                    yield return app;
                }
            }
        }
    }

    /// <summary>Выбирает .exe для папки установки. Нужен также источнику реестра.</summary>
    internal static IEnumerable<InstalledApplication> ScanFolder(
        string folder,
        string displayName,
        EnumerationOptions options,
        string sourceName = "ProgramFiles")
    {
        var executables = new List<string>();
        executables.AddRange(Directory.EnumerateFiles(folder, "*.exe", options));

        foreach (var sub in Directory.EnumerateDirectories(folder, "*", options))
        {
            executables.AddRange(Directory.EnumerateFiles(sub, "*.exe", options));
        }

        var candidates = executables.Where(path => !IsJunk(Path.GetFileNameWithoutExtension(path))).ToArray();
        var folderKey = ApplicationNames.Normalize(displayName);

        var related = candidates
            .Where(path =>
            {
                var stem = ApplicationNames.Normalize(Path.GetFileNameWithoutExtension(path));
                return stem.Length >= 2
                       && (folderKey.Contains(stem, StringComparison.Ordinal)
                           || stem.Contains(folderKey, StringComparison.Ordinal));
            })
            .OrderBy(path => path.Length)
            .Take(1)
            .ToArray();

        if (related.Length == 1)
        {
            yield return new InstalledApplication(displayName, related[0], sourceName);
            yield break;
        }

        // Нет имени, похожего на папку: берём единственный .exe в корне папки.
        var topLevel = candidates
            .Where(path => string.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (topLevel.Length == 1)
        {
            yield return new InstalledApplication(displayName, topLevel[0], sourceName);
        }
    }

    private static bool IsJunk(string stem) =>
        JunkExeMarkers.Any(marker => stem.Contains(marker, StringComparison.OrdinalIgnoreCase));
}
