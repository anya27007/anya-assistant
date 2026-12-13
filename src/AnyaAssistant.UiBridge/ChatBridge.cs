using System.Text.Json;
using AnyaAssistant.Application.Agent;

namespace AnyaAssistant.UiBridge;

public sealed class ChatBridge(AgentService agent, Action<string> send)
{
    private int _busy;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, TaskCompletionSource<bool>> _pending = new();

    private void Emit(string type, string text, Guid? id = null) =>
        send(JsonSerializer.Serialize(new { type, text, id }));

    public async Task ReceiveAsync(string json)
    {
        if (json.Length > 16384) return;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String) return;
            if (type.GetString() == "decision")
            {
                if (root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                    id.TryGetGuid(out var key) && root.TryGetProperty("allow", out var allow) &&
                    allow.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                    _pending.TryRemove(key, out var source))
                    source.TrySetResult(allow.GetBoolean());
                return;
            }

            if (type.GetString() != "ask" || !root.TryGetProperty("text", out var text)
                || text.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(text.GetString())
                || Interlocked.Exchange(ref _busy, 1) != 0) return;
            string answer;
            try
            {
                var result = await agent.ProcessAsync(text.GetString()!, ConfirmAsync);
                answer = result.BrainText;
            }
            catch (Exception)
            {
                answer = "Не удалось выполнить запрос. Проверьте доступ к данным.";
            }
            finally
            {
                Volatile.Write(ref _busy, 0);
            }
            Emit("reply", answer);
        }
        catch (JsonException) { /* Повреждённое сообщение игнорируется. */ }
    }

    private async ValueTask<AgentConfirmation> ConfirmAsync(ToolCallResult call, CancellationToken token)
    {
        if (call.RequiresExplicitConfirmation) return new(false);
        var id = Guid.NewGuid();
        var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = source;
        try
        {
            Emit("confirm", call.ConfirmationPrompt, id);
            return new(await source.Task.WaitAsync(TimeSpan.FromMinutes(4), token));
        }
        catch (TimeoutException) { return new(false); }
        finally { _pending.TryRemove(id, out _); }
    }
}
