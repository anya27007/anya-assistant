using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using AnyaAssistant.Studio;

namespace AnyaAssistant.UiBridge;

public sealed class ChatBridge(StudioSession session, Action<string> send, string channel) : IDisposable
{
    public event Action? Ready;
    private readonly NeuralSpeech _speech = new();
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
            "selectVoice" => count == 4 && root.TryGetProperty("speaker", out var speaker) &&
                speaker.ValueKind == JsonValueKind.String && NeuralSpeech.IsSupported(speaker.GetString()),
            "decision" => count == 5 && root.TryGetProperty("key", out var decision) &&
                decision.ValueKind == JsonValueKind.String && decision.TryGetGuid(out _) &&
                root.TryGetProperty("allow", out var allow) && allow.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => false
        };
    }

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
            if (!_lifetime.IsCancellationRequested)
                send(JsonSerializer.Serialize(new { id, type = kind, data }, JsonSerializerOptions.Web));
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
                        session.History, session.UndoPath, voice = _voice.Available, neural = _speech.Available, speaker = _speech.Selected, session.Model };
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
                case "selectVoice":
                    _speech.Select(root.GetProperty("speaker").GetString()!);
                    answer = _speech.Selected;
                    break;
                case "speak":
                    answer = await _speech.RenderAsync(root.GetProperty("text").GetString()!, ct);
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
        _speech.Dispose();
        _voice.Dispose();
        _lifetime.Dispose();
    }
}
