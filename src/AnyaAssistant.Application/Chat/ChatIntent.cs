using System.Text.RegularExpressions;

namespace AnyaAssistant.Application.Chat;

/// <summary>
/// Общие правила разбора реплики пользователя для всех оболочек (CLI, Studio, Web UI).
/// Первый шаг к единому ChatSession: пока это только чистые функции без состояния.
/// </summary>
public static class ChatIntent
{
    private static readonly string[] CommandPrefixes = ["открой ", "запусти ", "open ", "launch ", "включи "];

    /// <summary>Приводит реплику к виду, по которому принимаются решения о маршруте.</summary>
    public static string Normalize(string text)
    {
        var original = Regex.Replace(text.Trim().TrimEnd('.', '?', '!'), @"\s+", " ");
        // Распознаватель иногда разбивает обращение «Аня» перед названием сайта.
        if (Regex.IsMatch(original,
            @"^а не (?:открой|включи|запусти) ", RegexOptions.IgnoreCase))
            original = original[5..];
        foreach (var prefix in new[] { "привет аня ", "привет а не ", "аня, ", "аня ", "ань " })
            if (original.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                original = original[prefix.Length..].Trim();
                break;
            }
        foreach (var verb in CommandPrefixes)
            if (original.StartsWith(verb, StringComparison.OrdinalIgnoreCase))
                return verb + original[verb.Length..];
        var lower = original.ToLowerInvariant();
        return lower is "сколько сейчас времени" or "который сейчас час" or "скажи время" or "сколько время"
            ? "время" : lower;
    }

    /// <summary>Команда, которую можно выполнить без обращения к модели.</summary>
    public static bool IsCommand(string value) => value.StartsWith('/');

    /// <summary>Нужны ли инструменты: файлы, процессы, сайты, плагины и т.п.</summary>
    public static bool NeedsTools(string value, IReadOnlyCollection<string> tools) =>
        value.StartsWith("/agent ", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/search query ", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("/write ", StringComparison.OrdinalIgnoreCase);
}
