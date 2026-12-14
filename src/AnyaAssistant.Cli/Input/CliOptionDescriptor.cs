// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Input;

/// <summary>
/// Применяет глобальную опцию к накопленным значениям.
/// Возвращает текст ошибки использования или <see langword="null"/>.
/// </summary>
internal delegate string? CliOptionAction (CliOptions options, string? value);

/// <summary>
/// Описание глобальной опции CLI-хоста.
/// </summary>
/// <param name="Name">Основное имя, например <c>--log-level</c>.</param>
/// <param name="Aliases">Короткие псевдонимы, например <c>-v</c>.</param>
/// <param name="Action">Действие, применяющее опцию.</param>
/// <param name="Description">Описание для справки.</param>
/// <param name="AllowsArguments">Требует ли опция значение.</param>
internal sealed record CliOptionDescriptor (
    string Name,
    IReadOnlyList<string> Aliases,
    CliOptionAction Action,
    string Description,
    bool AllowsArguments);

/// <summary>
/// Таблица глобальных опций CLI-хоста: единственное место, где перечислены
/// имена опций, их псевдонимы и обработчики.
/// </summary>
internal static class CliOptionCatalog
{
    /// <summary>Маркер конца опций.</summary>
    public const string EndOfOptionsName = "--";

    /// <summary>Описание маркера конца опций для справки.</summary>
    public const string EndOfOptionsDescription =
        "конец опций; остаток передаётся команде как есть";

    private static readonly string[] LogLevels =
    [
        "trace", "debug", "info", "information", "warn", "warning",
        "error", "critical", "none"
    ];

    /// <summary>Все глобальные опции в порядке вывода в справке.</summary>
    public static IReadOnlyList<CliOptionDescriptor> All { get; } =
    [
        new ("--no-color", [], SetNoColor, "отключить цветной вывод", false),
        new ("--json", [], SetJson, "выводить результат и ошибки в JSON", false),
        new ("--config", [], SetConfig, "путь к файлу конфигурации", true),
        new ("--no-config", [], SetNoConfig, "не читать appsettings.json", false),
        new ("--data-dir", [], SetDataDirectory, "каталог данных", true),
        new ("--log-level", [], SetLogLevel, "уровень логирования (trace|debug|info|warn|error|critical|none)", true),
        new ("--verbose", ["-v"], SetVerbose, "подробное логирование (debug)", false),
        new ("--quiet", ["-q"], SetQuiet, "только ошибки (error)", false),
        new ("--non-interactive", [], SetNonInteractive, "запретить интерактивный режим", false),
        new ("--help", ["-h"], SetHelp, "показать эту справку", false),
        new ("--version", ["-V"], SetVersion, "показать версию", false)
    ];

    /// <summary>
    /// Находит описание по точному имени или псевдониму.
    /// </summary>
    /// <param name="token">Токен аргумента, например <c>-v</c>.</param>
    public static CliOptionDescriptor? Find (string token)
    {
        foreach (CliOptionDescriptor descriptor in All)
        {
            if (descriptor.Name == token)
            {
                return descriptor;
            }

            foreach (string alias in descriptor.Aliases)
            {
                if (alias == token)
                {
                    return descriptor;
                }
            }
        }

        return null;
    }

    private static string? SetNoColor (CliOptions options, string? value)
    {
        _ = value;
        options.NoColor = true;
        return null;
    }

    private static string? SetJson (CliOptions options, string? value)
    {
        _ = value;
        options.Json = true;
        return null;
    }

    private static string? SetConfig (CliOptions options, string? value)
    {
        options.ConfigPath = value;
        options.NoConfig = false;
        return null;
    }

    private static string? SetNoConfig (CliOptions options, string? value)
    {
        _ = value;
        options.NoConfig = true;
        options.ConfigPath = null;
        return null;
    }

    private static string? SetDataDirectory (CliOptions options, string? value)
    {
        options.DataDirectory = value;
        return null;
    }

    private static string? SetLogLevel (CliOptions options, string? value)
    {
        string normalized = value?.Trim ().ToLowerInvariant () ?? string.Empty;

        if (Array.IndexOf (LogLevels, normalized) < 0)
        {
            return $"Недопустимый уровень логирования: {value ?? "(пусто)"}. "
                + "Допустимо: trace, debug, info, information, warn, warning, error, critical, none.";
        }

        options.RequestedLogLevel = normalized;
        return null;
    }

    private static string? SetVerbose (CliOptions options, string? value)
    {
        _ = value;
        options.RequestedLogLevel = "debug";
        return null;
    }

    private static string? SetQuiet (CliOptions options, string? value)
    {
        _ = value;
        options.RequestedLogLevel = "error";
        return null;
    }

    private static string? SetNonInteractive (CliOptions options, string? value)
    {
        _ = value;
        options.NonInteractive = true;
        return null;
    }

    private static string? SetHelp (CliOptions options, string? value)
    {
        _ = value;
        options.RequestedAction = CliAction.Help;
        return null;
    }

    private static string? SetVersion (CliOptions options, string? value)
    {
        _ = value;
        options.RequestedAction = CliAction.Version;
        return null;
    }
}
