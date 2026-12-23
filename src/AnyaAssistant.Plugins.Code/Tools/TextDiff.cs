using System.Text;

namespace AnyaAssistant.Plugins.Code.Tools;

/// <summary>Компактный diff для подтверждения правки: только изменённые строки.</summary>
internal static class TextDiff
{
    private const int MaxCharacters = 32_000;

    public static string Create(string? before, string after)
    {
        string[] previous = before?.Split('\n') ?? [];
        string[] next = after.Split('\n');

        var first = 0;
        var end = 0;

        while (first < Math.Min(previous.Length, next.Length) &&
               previous[first] == next[first])
            first++;

        while (end < Math.Min(previous.Length, next.Length) - first &&
               previous[^(end + 1)] == next[^(end + 1)])
            end++;

        var removed = previous[first..^end];
        var added = next[first..^end];

        var builder = new StringBuilder();
        builder.Append("@@ строка ").Append(first + 1).Append(" @@");

        foreach (var line in removed)
            builder.Append('\n').Append("− ").Append(line);

        foreach (var line in added)
            builder.Append('\n').Append("+ ").Append(line);

        var text = builder.ToString();
        return text.Length <= MaxCharacters ? text : text[..MaxCharacters] + "\n…";
    }
}
