using System.Text.RegularExpressions;

namespace AnyaAssistant.Application.Chat;

/// <summary>
/// Общие правила разбора реплики пользователя для всех оболочек (CLI, Studio, Web UI).
/// Первый шаг к единому ChatSession: пока это только чистые функции без состояния.
/// </summary>
public static class ChatIntent
{
    private static readonly string[] CommandPrefixes = ["открой ", "запусти ", "open ", "launch "];

    private static readonly string[] ToolKeywords =
    [
        "файл", "папк", "каталог", "директор", "процесс", "компьютер", "систем", "окружени",
        "запуст", "откр", "поищи", "найди", "интернет", "сайт", "https://", "плагин", "инструмент",
        "рабочей област", "создай документ", "сохран", "прочитай", "приложен", "выполни",
        "file ", "folder", "search "
    ];

    /// <summary>Приводит реплику к виду, по которому принимаются решения о маршруте.</summary>
    public static string Normalize(string text)
    {
        var lower = text.Trim().ToLowerInvariant().TrimEnd('.', '?', '!');
        lower = Regex.Replace(lower, @"\s+", " ");
        // Vosk иногда разбивает обращение «Аня» перед названием сайта.
        if (Regex.IsMatch(lower,
            @"^а не (?:открой|включи|запусти) "))
            lower = lower[5..];
        foreach (var prefix in new[] { "привет аня ", "привет а не ", "аня, ", "аня ", "ань " })
            if (lower.StartsWith(prefix, StringComparison.Ordinal))
            {
                lower = lower[prefix.Length..].Trim();
                break;
            }
        return lower is "сколько сейчас времени" or "который сейчас час" or "скажи время" or "сколько время"
            ? "время" : lower;
    }

    /// <summary>Команда, которую можно выполнить без обращения к модели.</summary>
    public static bool IsCommand(string value) =>
        value is "помощь" or "help" or "время" or "сколько времени" or "который час" or "покажи время"
        || value.StartsWith("включи ", StringComparison.Ordinal)
        || CommandPrefixes.Any(p => value.StartsWith(p, StringComparison.Ordinal));

    /// <summary>Нужны ли инструменты: файлы, процессы, сайты, плагины и т.п.</summary>
    public static bool NeedsTools(string value, IReadOnlyCollection<string> tools) =>
        value.StartsWith("/agent ", StringComparison.Ordinal)
        || tools.Any(t => value.Contains(t, StringComparison.OrdinalIgnoreCase))
        || ToolKeywords.Any(s => value.Contains(s, StringComparison.Ordinal));
}
