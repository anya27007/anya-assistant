using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Runtime;

namespace AnyaAssistant.UiBridge;

public sealed class ChatBridge(StudioSession session, Action<string> send, string channel) : IDisposable
{
    public event Action? Ready;
    private readonly Voice _voice = new();
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<bool>> _pending = new();
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _requests = new();
    private readonly CancellationTokenSource _lifetime = new();
    private (int Id, Microphone Mic)? _capture;
    private readonly object _captureLock = new();
    private int _busy;

    private static bool Valid(JsonElement root, string channel)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("channel", out var key) || key.ValueKind != JsonValueKind.String || !key.ValueEquals(channel) ||
            !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var n) || n <= 0 ||
            !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) return false;

        var count = root.EnumerateObject().Count();
        return type.GetString() switch
        {
            "ready" or "state" or "voice" or "stop" or "cancel" => count == 3,
            "ask" or "speak" => count == 4 && root.TryGetProperty("text", out var text) &&
                text.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(text.GetString()) &&
                text.GetString()!.Length <= (type.ValueEquals("ask") ? 4096 : 600),
            "decision" => count == 5 && root.TryGetProperty("key", out var decision) &&
                decision.ValueKind == JsonValueKind.String && decision.TryGetGuid(out _) &&
                root.TryGetProperty("allow", out var allow) && allow.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "cloud" => count == 7 &&
                CloudField(root, "provider", 1, 32) &&
                CloudField(root, "endpoint", 0, 500) &&
                CloudField(root, "model", 0, 200) &&
                CloudField(root, "key", 0, 512),
            _ => false
        };
    }

    private static bool CloudField(JsonElement root, string name, int minLength, int maxLength) =>
        root.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        value.GetString() is string text &&
        text.Length >= minLength && text.Length <= maxLength;

    public async Task ReceiveAsync(string json)
    {
        JsonElement root;
        try
        {
            if (json.Length > 16384 || Encoding.UTF8.GetByteCount(json) > 16384) throw new JsonException();
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 3, AllowDuplicateProperties = false });
            if (!Valid(doc.RootElement, channel)) throw new JsonException();
            root = doc.RootElement.Clone();
        }
        catch (JsonException) { session.AuditRejection(); return; }

        int id = root.GetProperty("id").GetInt32();
        var type = root.GetProperty("type").GetString();
        void Emit(string kind, object data)
        {
            if (_lifetime.IsCancellationRequested) return;
            var message = JsonSerializer.SerializeToNode(new { id, type = kind, data }, JsonSerializerOptions.Web);
            Clean(message);
            send(message!.ToJsonString(JsonSerializerOptions.Web));
        }
        if (type == "ready") { Ready?.Invoke(); return; }
        if (type == "decision")
        {
            if (_pending.TryRemove(root.GetProperty("key").GetGuid(), out var reply))
                reply.TrySetResult(root.GetProperty("allow").GetBoolean());
            else session.AuditRejection();
            return;
        }
        if (type == "cancel")
        {
            if (_requests.TryGetValue(id, out var cancel))
                try { cancel.Cancel(); } catch (ObjectDisposedException) { }
            return;
        }
        if (type == "stop")
        {
            lock (_captureLock)
                if (_capture is { } capture && capture.Id == id) capture.Mic.Stop();
            return;
        }

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var ct = lifetime.Token;
        if (!_requests.TryAdd(id, lifetime)) { session.AuditRejection(); return; }
        bool exclusive = type != "state";
        if (_requests.Count > 8 || (exclusive && Interlocked.Exchange(ref _busy, 1) != 0))
        {
            _requests.TryRemove(id, out _);
            Emit("error", "Дождитесь завершения запроса.");
            return;
        }

        async Task<bool> Confirm(string prompt)
        {
            var key = Guid.NewGuid();
            var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[key] = source;
            try
            {
                Emit("confirm", new { key, prompt });
                return await source.Task.WaitAsync(TimeSpan.FromMinutes(4), ct);
            }
            catch (TimeoutException) { return false; }
            finally { _pending.TryRemove(key, out _); }
        }

        object answer;
        string kind = "reply";
        try
        {
            switch (type)
            {
                case "state":
                    answer = new { session.Mode, session.User, session.Chats, session.Workspace, session.Tools,
                        session.History, session.UndoPath, voice = _voice.Available, session.Model,
                        cloud = session.CloudInfo };
                    break;
                case "cloud":
                    string cloudEndpoint = root.GetProperty("endpoint").GetString()!;
                    string cloudKey = root.GetProperty("key").GetString()!;
                    Reply cloudReply = session.ConfigureCloud(
                        root.GetProperty("provider").GetString()!,
                        string.IsNullOrWhiteSpace(cloudEndpoint) ? null : cloudEndpoint,
                        root.GetProperty("model").GetString()!,
                        string.IsNullOrWhiteSpace(cloudKey) ? null : cloudKey);
                    answer = new { text = cloudReply.Text, cloud = session.CloudInfo };
                    break;
                case "voice":
                    if (!_voice.Available) throw new InvalidOperationException("Модель Vosk не установлена.");
                    var mic = new Microphone();
                    lock (_captureLock) _capture = (id, mic);
                    byte[] audio;
                    try { audio = await mic.CaptureAsync(level => Emit("level", level), ct); }
                    finally { lock (_captureLock) _capture = null; }
                    Emit("recognizing", true);
                    answer = new { text = audio.Length < 4000 ? "" : _voice.Transcribe(audio) };
                    break;
                case "speak" when OperatingSystem.IsWindows():
                    answer = Speaker.Render(UiText.Clean(root.GetProperty("text").GetString()!));
                    break;
                case "ask":
                    answer = await session.Ask(root.GetProperty("text").GetString()!, Confirm, ct,
                        part => { Emit("delta", part); return Task.CompletedTask; });
                    break;
                default: throw new PlatformNotSupportedException();
            }
        }
        catch (Exception e) { kind = "error"; answer = SessionErrors.Error(e); }
        finally
        {
            _requests.TryRemove(id, out _);
            if (exclusive) Volatile.Write(ref _busy, 0);
        }
        Emit(kind, answer);
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _voice.Dispose();
        _lifetime.Dispose();
    }

    /// <summary>Рекурсивно чистит все строки ответа, чтобы ESC и прочие управляющие символы не попали в UI.</summary>
    private static void Clean(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToArray())
                {
                    var value = obj[key];
                    if (value is JsonValue text && text.TryGetValue<string>(out var content))
                        obj[key] = UiText.Clean(content);
                    else
                        Clean(value);
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    var value = array[i];
                    if (value is JsonValue text && text.TryGetValue<string>(out var content))
                        array[i] = UiText.Clean(content);
                    else
                        Clean(value);
                }
                break;
        }
    }
}
