namespace AnyaAssistant.Abstractions.Models;

/// <summary>Тип совпадения названия приложения с поисковым запросом.</summary>
public enum MatchKind
{
    /// <summary>Точное совпадение нормализованного названия.</summary>
    Exact,

    /// <summary>Название начинается с нормализованного запроса.</summary>
    Prefix,

    /// <summary>Нормализованный запрос встречается в названии.</summary>
    Contains
}

/// <summary>Приложение, найденное каталогом приложений.</summary>
/// <param name="Name">Отображаемое имя.</param>
/// <param name="Path">Полный путь к .exe или .lnk либо цель shell:AppsFolder\AUMID.</param>
/// <param name="Source">Источник: StartMenu, Registry, ProgramFiles и т.д.</param>
/// <param name="MatchKind">Тип совпадения с последним запросом. По умолчанию — вхождение.</param>
public sealed record InstalledApplication(
    string Name,
    string Path,
    string Source,
    MatchKind MatchKind = AnyaAssistant.Abstractions.Models.MatchKind.Contains);

/// <summary>Разбор и проверка целей запуска приложений Microsoft Store (AUMID).</summary>
public static class ApplicationLaunchTargets
{
    /// <summary>Префикс цели запуска приложения Магазина.</summary>
    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    /// <summary>Проверяет, что путь — корректная цель shell:AppsFolder\AUMID.</summary>
    public static bool IsAppsFolderTarget(string? path) => GetAumid(path) is not null;

    /// <summary>Возвращает AUMID из цели shell:AppsFolder\... или null, если цель некорректна.</summary>
    public static string? GetAumid(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var target = path.Trim();

        if (!target.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var aumid = target[AppsFolderPrefix.Length..];

        return IsValidAumid(aumid) ? aumid : null;
    }

    /// <summary>Собирает цель запуска shell:AppsFolder\AUMID из AUMID.</summary>
    public static string? CreateAppsFolderTarget(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid))
        {
            return null;
        }

        var value = aumid.Trim();

        return IsValidAumid(value) ? AppsFolderPrefix + value : null;
    }

    private static bool IsValidAumid(string value) =>
        value.Length > 0
        && !value.Any(ch => ch is '\\' or '/' or ':' or '"' or '\r' or '\n' or '\t');
}
