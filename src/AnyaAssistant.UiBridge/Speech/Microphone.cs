// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using NAudio;
using NAudio.Wave;

namespace AnyaAssistant.UiBridge;

internal sealed class Microphone(VoiceSettings settings)
{
    private readonly TaskCompletionSource _stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Stop() => _stop.TrySetResult();

    // Номера WinMM могут меняться при подключении устройств. Ищем заново при каждой записи.
    internal static Dictionary<string, int> List()
    {
        Dictionary<string, int> inputs = new(StringComparer.Ordinal);
        if (!OperatingSystem.IsWindows()) return inputs;
        var count = WaveInEvent.DeviceCount;
        for (var i = 0; i < count; i++)
        {
            try
            {
                var name = WaveInEvent.GetCapabilities(i).ProductName;
                var label = name;
                for (var suffix = 2; !inputs.TryAdd(label, i); suffix++) label = $"{name} ({suffix})";
            }
            catch (MmException) { /* Устройство отключилось при опросе. */ }
        }
        return inputs;
    }

    public async IAsyncEnumerable<float[]> CaptureAsync(Action<double> meter,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var device = -1;
        if (settings.Microphone.Length > 0 && !List().TryGetValue(settings.Microphone, out device))
            throw new InvalidOperationException("Микрофон отключён. Выберите другой в настройках голоса.");
        using var input = new WaveInEvent { DeviceNumber = device, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
        var frames = Channel.CreateUnbounded<float[]>(new() { SingleReader = true, SingleWriter = true });
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        input.DataAvailable += (_, e) =>
        {
            if (token.IsCancellationRequested) return;
            var samples = Voice.ConvertPcm16(e.Buffer.AsSpan(0, e.BytesRecorded));
            frames.Writer.TryWrite(samples);
            double power = 0;
            foreach (var sample in samples) power += sample * sample;
            var level = Math.Sqrt(power / Math.Max(1, samples.Length));
            meter(level);
        };
        input.RecordingStopped += (_, e) =>
        {
            frames.Writer.TryComplete(e.Exception);
            stopped.TrySetResult();
        };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(settings.MaxSeconds));
        using var registration = limit.Token.Register(Stop);
        input.StartRecording();
        var stop = StopWhenRequestedAsync();
        try
        {
            await foreach (var frame in frames.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                yield return frame;
            }
        }
        finally
        {
            Stop();
            await stop.ConfigureAwait(false);
        }

        async Task StopWhenRequestedAsync()
        {
            await _stop.Task.ConfigureAwait(false);
            input.StopRecording();
            await stopped.Task.ConfigureAwait(false);
        }
    }
}
