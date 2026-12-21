using System.Text.Json;
using System.Text.RegularExpressions;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Brains.CommandOnly;

internal static class TextCommandParser
{
    // При стандартном лимите в пять итераций последняя нужна для ответа.
    internal const int MaxCommands = 4;
    private static readonly string[] OpenPrefixes = ["открой ", "запусти ", "open ", "launch "];

    internal sealed record Command(string Description, ToolCallRequest Call, bool OpenFoundSite = false);

    internal static string Normalize(string message) =>
        Regex.Replace(message.Trim(), @"\s+", " ").TrimEnd('.', '!', '?').TrimEnd();

    public static IReadOnlyList<Command> Parse(string message, IApplicationCatalog? catalog = null)
    {
        if (message.Length > 512)
            return [];

        var text = Normalize(message);
        var commands = new List<Command>();
        var canOmitVerb = false;
        foreach (var original in Split(text))
        {
            var part = original.ToLowerInvariant();
            if (commands.Count == MaxCommands || part.Length == 0)
                return [];

            if (part is "сколько времени" or "который час" or "покажи время" or "время")
            {
                commands.Add(new("Показать время", new ToolCallRequest { ToolName = ToolNames.GetDateTime }));
                canOmitVerb = false;
                continue;
            }

            var prefix = OpenPrefixes.FirstOrDefault(p => part.StartsWith(p, StringComparison.Ordinal));
            var play = part.StartsWith("включи ", StringComparison.Ordinal);
            if (prefix is null && !play && !canOmitVerb)
                return [];

            var name = original[(play ? "включи ".Length : (prefix?.Length ?? 0))..];
            if (name.StartsWith("мне ", StringComparison.OrdinalIgnoreCase))
                name = name[4..];

            if (name.ToLowerInvariant() is "мне" or "открой" or "запусти" or "open" or "launch" or "ещё" or "еще" or "что-то" or "что то" or "чё то" or "чё-то" or "че то" or "че-то")
                return [];

            if (name.Length >= 2 && (name[0], name[^1]) is ('"', '"') or ('«', '»') or ('\'', '\''))
                name = name[1..^1].Trim();

            if (name.Length == 0 || !name.Any(char.IsLetterOrDigit))
                return [];

            var site = name.StartsWith("сайт ", StringComparison.OrdinalIgnoreCase);
            if (site) name = name[5..].Trim();
            const string suffix = " пожалуйста";
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) name = name[..^suffix.Length].Trim();
            if (name.Length == 0) return [];

            var path = Path.IsPathFullyQualified(name);
            var domain = !path && !name.Contains(' ') && name.Contains('.') &&
                !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            if (!domain && !path) name = name.ToLowerInvariant();
            var trySite = prefix is "открой " or "open " or null;
            if (site || play || (trySite && (domain || catalog?.Find(name, 1).Count == 0)))
            {
                var url = name.Contains("://") ? name : "https://" + name;
                commands.Add(new($"Открыть сайт «{name}»", new ToolCallRequest
                {
                    ToolName = domain ? ToolNames.OpenSite : ToolNames.FindSite,
                    Arguments = domain ? JsonSerializer.Serialize(new { url }) : JsonSerializer.Serialize(new { query = name })
                }, OpenFoundSite: !domain));
                canOmitVerb = true;
                continue;
            }

            commands.Add(new($"Открыть «{name}»", new ToolCallRequest
            {
                ToolName = ToolNames.OpenApp,
                Arguments = JsonSerializer.Serialize(new { application = name })
            }));
            canOmitVerb = true;
        }

        return commands;
    }

    private static IEnumerable<string> Split(string text)
    {
        // Внутри кавычек союзы и запятые входят в название приложения.
        var start = 0;
        const string tokens = """
            (?<quoted> "[^"]*" | «[^»]*» | (?<!\w)'[^']*' )
            | (?<unclosed> ["«»] | (?<!\w)' )
            | [,;]\s*(?:и\b\s*)?(?:ещ[её]\b\s*)?
            | \b(?:и|and)\b(?:\s+ещ[её]\b)?
            """;
        foreach (Match token in Regex.Matches(text, tokens, RegexOptions.IgnorePatternWhitespace | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            if (token.Groups["unclosed"].Success)
            {
                yield return string.Empty;
                yield break;
            }

            if (token.Groups["quoted"].Success)
                continue;

            yield return text[start..token.Index].Trim();
            start = token.Index + token.Length;
        }

        yield return text[start..].Trim();
    }
}
