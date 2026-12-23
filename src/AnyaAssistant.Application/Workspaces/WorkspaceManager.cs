namespace AnyaAssistant.Application.Workspaces;

/// <summary>
/// Выбор, проверка и нормализация корня рабочей области.
/// Инструменты получают уже проверенный путь и сами папки не создают.
/// </summary>
public sealed class WorkspaceManager
{
    /// <summary>Возвращает полный путь корня. Папка должна существовать.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Экземплярный API менеджера рабочей области.")]
    public string OpenExisting(string path)
    {
        var root = Normalize(path);

        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException(
                $"Рабочая область не найдена: {root}");
        }

        EnsureNotReparsePoint(root);
        return root;
    }

    /// <summary>Возвращает полный путь корня. Создаёт папку, если её нет.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Экземплярный API менеджера рабочей области.")]
    public string OpenOrCreate(string path)
    {
        var root = Normalize(path);

        if (!Directory.Exists(root))
        {
            Directory.CreateDirectory(root);
        }

        EnsureNotReparsePoint(root);
        return root;
    }

    private static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException(
                "Путь рабочей области не может быть пустым.",
                nameof(path));
        }

        var full = Path.GetFullPath(path);
        var rootOfPath = Path.GetPathRoot(full);

        // Корень диска нельзя делать рабочей областью.
        if (string.Equals(full, rootOfPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Корень диска нельзя использовать как рабочую область.",
                nameof(path));
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static void EnsureNotReparsePoint(string root)
    {
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
        {
            throw new UnauthorizedAccessException(
                "Рабочая область не может быть символической ссылкой.");
        }
    }
}
