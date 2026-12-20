// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Chat;

/// <summary>Доступные режимы мозга и их нормализация для конфига, CLI, чата и WebUI.</summary>
public static class BrainModes
{
    public const string CommandOnly = "CommandOnly";
    public const string Local = "Local";
    public const string Cloud = "Cloud";

    public static IReadOnlyList<string> All { get; } = [CommandOnly, Local, Cloud];

    public static string Normalize(string? mode)
    {
        string value = mode?.Trim().ToLowerInvariant() ?? string.Empty;
        return value switch
        {
            "" or "command-only" or "commandonly" or "command" => CommandOnly,
            "local" or "ollama" or "local-ollama" => Local,
            "cloud" or "cloudapi" or "cloud-api" or "api" => Cloud,
            _ when value.StartsWith("plugin.", StringComparison.Ordinal) => value,
            _ => throw new InvalidOperationException(
                $"Неизвестный режим: {mode}. Доступны: CommandOnly, Local, Cloud.")
        };
    }

    public static string DisplayName(string mode) => Normalize(mode) switch
    {
        CommandOnly => "CommandOnly",
        Local => "Local Ollama",
        Cloud => "Cloud API",
        _ => mode
    };
}

/// <summary>Создаёт нужный IBrain по выбору режима без перезапуска приложения.</summary>
public interface IBrainRuntime
{
    IReadOnlyList<string> AvailableModes { get; }

    IBrain CreateBrain(string mode);

    string ModelFor(string mode);

    HttpClient? CreateLocalChatClient();
}
