// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Chat;

/// <summary>
/// Локальный голосовой/текстовый чат через потоковый API Ollama. Логика живет
/// в Application и используется всеми оболочками через <see cref="ChatSession"/>.
/// </summary>
public static class LiveChat
{
    // Оставляем обёртки ради существующих вызовов Studio/CLI; правила живут в ChatIntent.
    public static string Normalize(string text) => ChatIntent.Normalize(text);

    public static bool IsCommand(string value) => ChatIntent.IsCommand(value);

    public static bool NeedsTools(string value, string[] tools) => ChatIntent.NeedsTools(value, tools);

    /// <summary>Параметр think понимают только модели семейства gpt-oss (как в LocalOllamaBrain).</summary>
    public static bool SupportsThinking(string model) =>
        model.StartsWith("gpt-oss", StringComparison.OrdinalIgnoreCase);

    public static async Task<string> Stream(HttpClient client, string text, Profile user,
        IReadOnlyList<Turn> history, Func<string, Task>? onText, CancellationToken token, string model = "gpt-oss:20b")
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
        var payload = new Dictionary<string, object?>
        {
            ["model"] = model,
            ["stream"] = true,
            ["keep_alive"] = "45m",
            ["messages"] = messages,
            ["options"] = new { num_predict = 1024 }
        };
        // Ollama отклоняет think у моделей без поддержки рассуждений, поэтому
        // отправляем поле только там, где оно действительно работает.
        if (SupportsThinking(model)) payload["think"] = "low";
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat")
        {
            Content = JsonContent.Create(payload)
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
