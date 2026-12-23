// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge.Handlers;
using AnyaAssistant.UiBridge.Messages;
using AnyaAssistant.UiBridge.Validation;

namespace AnyaAssistant.UiBridge;

public sealed class ChatBridge : IDisposable
{
    private readonly StudioSession _session;
    private readonly Action<string> _send;
    private readonly string _channel;
    private readonly Voice _voice = new();
    private readonly Speaker _speaker = new();
    private readonly BridgeHandlerDispatcher _handlers;
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<bool>> _pending = new();
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _requests = new();
    private readonly CancellationTokenSource _lifetime = new();
    private (int Id, Microphone Mic)? _capture;
    private readonly object _captureLock = new();
    private int _busy;

    public ChatBridge(StudioSession session, Action<string> send, string channel,
        Func<DesktopRequest, DesktopState>? desktop = null)
    {
        _session = session;
        _send = send;
        _channel = channel;
        _handlers = new BridgeHandlerDispatcher(_voice, _speaker, session.DataDirectory, desktop);
    }

    public event Action? Ready;

    public async Task ReceiveAsync(string json)
    {
        if (!MessageValidator.TryParse(json, _channel, out var parsed) || parsed is null)
        {
            _session.AuditRejection();
            return;
        }

        var message = parsed;
        switch (message)
        {
            case ReadyMessage:
                Ready?.Invoke();
                return;
            case DecisionMessage decision:
                if (_pending.TryRemove(decision.Key, out var reply))
                    reply.TrySetResult(decision.Allow);
                else
                    _session.AuditRejection();
                return;
            case CancelMessage cancel:
                if (_requests.TryGetValue(cancel.Id, out var source))
                    try { source.Cancel(); } catch (ObjectDisposedException) { }
                return;
            case StopMessage stop:
                lock (_captureLock)
                    if (_capture is { } capture && capture.Id == stop.Id) capture.Mic.Stop();
                return;
        }

        int id = message.Id;
        void Emit(string kind, object data)
        {
            if (_lifetime.IsCancellationRequested) return;
            _send(OutgoingMessage.Serialize(id, kind, data));
        }

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var ct = lifetime.Token;
        if (!_requests.TryAdd(id, lifetime))
        {
            _session.AuditRejection();
            return;
        }

        bool exclusive = _handlers.IsExclusive(message);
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
            finally
            {
                ((ICollection<KeyValuePair<Guid, TaskCompletionSource<bool>>>)_pending)
                    .Remove(new KeyValuePair<Guid, TaskCompletionSource<bool>>(key, source));
            }
        }

        void SetCapture(Microphone? microphone)
        {
            lock (_captureLock)
                _capture = microphone == null ? null : (id, microphone);
        }

        object answer;
        string kind = "reply";
        try
        {
            var context = new BridgeHandlerContext(_session, Confirm, Emit, SetCapture, ct);
            answer = await _handlers.ExecuteAsync(message, context);
        }
        catch (Exception e)
        {
            kind = "error";
            answer = SessionErrors.Error(e);
        }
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
        _speaker.Dispose();
        _lifetime.Dispose();
    }
}
