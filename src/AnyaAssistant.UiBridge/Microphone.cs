using NAudio.Wave;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace AnyaAssistant.UiBridge;

internal sealed class Microphone
{
    private readonly TaskCompletionSource _stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Stop() => _stop.TrySetResult();

    public async IAsyncEnumerable<float[]> CaptureAsync(Action<double> meter,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var input = new WaveInEvent { DeviceNumber = -1, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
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
        limit.CancelAfter(TimeSpan.FromSeconds(30));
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
