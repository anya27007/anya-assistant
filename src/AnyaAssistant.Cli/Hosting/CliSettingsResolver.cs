// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Сводит настройки CLI по приоритету: аргумент &gt; окружение &gt;
/// appsettings.json &gt; значение по умолчанию.
/// </summary>
internal static class CliSettingsResolver
{
    private static readonly Dictionary<string, LogLevel> LogLevelNames = new (StringComparer.OrdinalIgnoreCase)
    {
        ["trace"] = LogLevel.Trace,
        ["debug"] = LogLevel.Debug,
        ["info"] = LogLevel.Information,
        ["information"] = LogLevel.Information,
        ["warn"] = LogLevel.Warning,
        ["warning"] = LogLevel.Warning,
        ["error"] = LogLevel.Error,
        ["critical"] = LogLevel.Critical,
        ["none"] = LogLevel.None
    };

    /// <summary>
    /// Вычисляет итоговые настройки.
    /// </summary>
    /// <param name="options">Опции, разобранные из аргументов.</param>
    /// <param name="configuration">Конфигурация (JSON и переменные окружения).</param>
    /// <param name="outputRedirected">Перенаправлен ли stdout.</param>
    public static CliSettings Resolve (
        CliOptions options,
        IConfiguration configuration,
        bool outputRedirected)
    {
        ArgumentNullException.ThrowIfNull (options);
        ArgumentNullException.ThrowIfNull (configuration);

        string? configuredDataDirectory = options.DataDirectory;
        if (string.IsNullOrWhiteSpace (configuredDataDirectory))
        {
            configuredDataDirectory = configuration["DataDirectory"];
        }

        string dataDirectory = ChatSession.ResolveDataDirectory (configuredDataDirectory);

        string? configuredLogLevel = configuration["LogLevel"];
        string logLevelText = options.RequestedLogLevel
            ?? (string.IsNullOrWhiteSpace (configuredLogLevel)
                ? "information"
                : configuredLogLevel);

        LogLevel logLevel = ParseLogLevel (logLevelText);

        bool json = ResolveJson (options, configuration);
        bool nonInteractive = options.NonInteractive || ReadBoolean (configuration["NonInteractive"]);

        bool noColor = options.NoColor
            || !string.IsNullOrEmpty (Environment.GetEnvironmentVariable ("NO_COLOR"))
            || ReadBoolean (configuration["NoColor"])
            || outputRedirected;

        return new CliSettings (
            UseColor: !noColor,
            Json: json,
            NonInteractive: nonInteractive,
            DataDirectory: dataDirectory,
            LogLevel: logLevel);
    }

    /// <summary>
    /// Определяет JSON-режим без разбора остальных настроек. Нужен для ошибок
    /// разбора, где недопустимый LogLevel не должен скрывать JSON-вывод.
    /// </summary>
    /// <param name="options">Опции, разобранные из аргументов.</param>
    /// <param name="configuration">Конфигурация (JSON и переменные окружения).</param>
    public static bool ResolveJson (CliOptions options, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull (options);
        ArgumentNullException.ThrowIfNull (configuration);

        return options.Json || ReadBoolean (configuration["Json"]);
    }

    private static LogLevel ParseLogLevel (string value)
    {
        string normalized = value.Trim ();

        if (LogLevelNames.TryGetValue (normalized, out LogLevel named))
        {
            return named;
        }

        if (Enum.TryParse (normalized, ignoreCase: true, out LogLevel parsed)
            && Enum.IsDefined (parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException (
            $"Недопустимый уровень логирования: {value}. "
            + "Допустимо: trace, debug, info, warn, error, critical, none.");
    }

    private static bool ReadBoolean (string? value)
        => bool.TryParse (value, out bool result) && result;
}
