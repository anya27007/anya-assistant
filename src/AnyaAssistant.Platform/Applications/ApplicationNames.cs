using System.Text;

namespace AnyaAssistant.Platform.Applications;

/// <summary>Нормализация названий и русские псевдонимы для поиска приложений.</summary>
public static class ApplicationNames
{
    private static readonly IReadOnlyDictionary<string, string> Aliases =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["чаджбд"] = "chatgpt",
            ["чатгпт"] = "chatgpt",
            ["чат гпт"] = "chatgpt",
            ["чат джипити"] = "chatgpt",
            ["дискорд"] = "discord",
            ["калькулятор"] = "calculator",
            ["блокнот"] = "notepad",
            ["пейнт"] = "paint",
            ["проводник"] = "explorer",
            ["хром"] = "chrome",
            ["гугл хром"] = "chrome",
            ["фаерфокс"] = "firefox",
            ["файрфокс"] = "firefox",
            ["телеграм"] = "telegram",
            ["стим"] = "steam",
            ["спотифай"] = "spotify",
            ["визуал студио"] = "visual studio",
            ["ворд"] = "word",
            ["эксель"] = "excel"
        };

    /// <summary>Строчные буквы и цифры. Пробелы, дефисы и знаки убираются.</summary>
    public static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return builder.ToString();
    }

    /// <summary>Нормализованный запрос с учётом русских псевдонимов.</summary>
    public static string NormalizeQuery(string query)
    {
        var lowered = (query ?? string.Empty).Trim().ToLowerInvariant();

        return Aliases.TryGetValue(lowered, out var alias)
            ? Normalize(alias)
            : Normalize(lowered);
    }
}
