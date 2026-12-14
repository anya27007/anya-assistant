// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Input;

using System.Text.Json;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Вывод результата и ошибок CLI-хоста. В JSON-режиме всё пишется в stdout,
/// в обычном режиме ошибки уходят в stderr.
/// </summary>
internal static class CliOutput
{
    private static readonly JsonSerializerOptions JsonOptions = new ()
    {
        WriteIndented = true
    };

    /// <summary>
    /// Печатает ошибку использования и код возврата 2.
    /// </summary>
    public static void WriteUsageError (string error, CliOptions options)
    {
        ArgumentNullException.ThrowIfNull (options);
        WriteUsageError (error, options.Json);
    }

    /// <summary>
    /// Печатает ошибку использования.
    /// </summary>
    public static void WriteUsageError (string error, bool json)
    {
        if (json)
        {
            WriteJson (new { ok = false, error });
            return;
        }

        Console.Error.WriteLine (TerminalText.Sanitize (error));
        Console.Error.WriteLine ("См. --help.");
    }

    /// <summary>
    /// Печатает ошибку выполнения.
    /// </summary>
    public static void WriteExecutionError (string error, CliOptions options)
    {
        ArgumentNullException.ThrowIfNull (options);
        WriteExecutionError (error, options.Json);
    }

    /// <summary>
    /// Печатает ошибку выполнения.
    /// </summary>
    public static void WriteExecutionError (string error, bool json)
    {
        if (json)
        {
            WriteJson (new { ok = false, error });
            return;
        }

        Console.Error.WriteLine (TerminalText.Sanitize (error));
    }

    /// <summary>
    /// Сериализует объект в stdout в виде JSON.
    /// </summary>
    public static void WriteJson (object payload)
        => Console.Out.WriteLine (JsonSerializer.Serialize (payload, JsonOptions));
}
