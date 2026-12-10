using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>Ярлыки (.lnk) из меню «Пуск». Запуск идёт через ярлык, как у пользователя.</summary>
public sealed class StartMenuApplicationSource : IApplicationSource
{
    private static readonly string[] JunkMarkers = ["uninstall", "удалить", "удаление", "readme", "help", "справка", "documentation"];

    private readonly IReadOnlyList<string> _roots;

    public StartMenuApplicationSource(IEnumerable<string> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        _roots = roots.Where(r => !string.IsNullOrWhiteSpace(r)).ToArray();
    }

    public int Priority => 50;

    public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = true,
            MaxRecursionDepth = 4,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        foreach (var root in _roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(root, "*.lnk", options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var name = Path.GetFileNameWithoutExtension(file);

                if (JunkMarkers.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                yield return new InstalledApplication(name, file, "StartMenu");
            }
        }
    }
}
