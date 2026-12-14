using System.Text;
using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Studio;

public static class LiveChat
{
    public static string Normalize(string text)
    {
        var lower = text.Trim().ToLowerInvariant().TrimEnd('.', '?', '!');
        lower = System.Text.RegularExpressions.Regex.Replace(lower, @"\s+", " ");
        // Vosk иногда разбивает обращение «Аня» перед названием сайта.
        if (System.Text.RegularExpressions.Regex.IsMatch(lower,
            @"^а не (?:открой|включи|запусти) (?:мне )?(?:сайт )?(?:ю ?т|you ?tube|www\.youtube)"))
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

    public static bool IsCommand(string value) =>
        value is "помощь" or "help" or "время" or "сколько времени" or "который час" or "покажи время"
        || System.Text.RegularExpressions.Regex.IsMatch(value, @"^включи (?:мне )?(?:сайт )?(?:ю ?т|you ?tube|www\.youtube)")
        || new[] { "открой ", "запусти ", "open ", "launch " }.Any(p => value.StartsWith(p, StringComparison.Ordinal));

    public static bool NeedsTools(string value, string[] tools) =>
        value.StartsWith("/agent ", StringComparison.Ordinal)
        || tools.Any(t => value.Contains(t, StringComparison.OrdinalIgnoreCase))
        || new[] { "файл", "папк", "каталог", "директор", "процесс", "компьютер", "систем", "окружени",
            "запуст", "откр", "поищи", "найди", "интернет", "сайт", "https://", "плагин", "инструмент",
            "рабочей област", "создай документ", "сохран", "прочитай", "приложен", "выполни", "file ", "folder", "search " }
            .Any(s => value.Contains(s, StringComparison.Ordinal));

    public static async Task<string> Stream(HttpClient client, string text, Profile user,
        IReadOnlyList<Turn> history, Func<string, Task>? onText, CancellationToken token)
    {
        var messages = new List<object>
        {
            new { role = "system", content = $"Ты Аня. Отвечай по-русски, естественно и кратко, если не просят подробно. В этом режиме ты только разговариваешь. Не утверждай, что выполнила действие. Для инструментов есть /agent. Имя пользователя: {user.Name}. Предпочтения: {user.Preferences}" }
        };
        foreach (var turn in history.TakeLast(4))
        {
            messages.Add(new { role = "user", content = turn.Question[..Math.Min(400, turn.Question.Length)] });
            messages.Add(new { role = "assistant", content = turn.Answer[..Math.Min(450, turn.Answer.Length)] });
        }
        messages.Add(new { role = "user", content = text });
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat")
        {
            Content = JsonContent.Create(new { model = StudioSession.Model, stream = true, think = "low",
                keep_alive = "45m", messages, options = new { num_predict = 1024 } })
        };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        using var input = new StreamReader(await response.Content.ReadAsStreamAsync(token));
        var output = new StringBuilder();
        while (await input.ReadLineAsync(token) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var json = JsonDocument.Parse(line);
            var root = json.RootElement;
            if (root.TryGetProperty("error", out _)) throw new IOException("Ollama остановила генерацию. Повторите запрос.");
            if (root.TryGetProperty("message", out var message) &&
                message.TryGetProperty("content", out var part) && part.GetString() is { Length: > 0 } content)
            {
                output.Append(content);
                if (onText != null) await onText(content);
            }
            if (root.TryGetProperty("done", out var done) && done.GetBoolean())
            {
                if (output.Length == 0) break;
                return output.ToString().Trim();
            }
        }
        throw new IOException("Модель не завершила ответ. Попробуйте ещё раз.");
    }
}
