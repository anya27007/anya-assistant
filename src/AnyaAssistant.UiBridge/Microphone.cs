using NAudio.Wave;

namespace AnyaAssistant.UiBridge;

internal sealed class Microphone
{
    private readonly TaskCompletionSource _stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Stop() => _stop.TrySetResult();

    public async Task<byte[]> CaptureAsync(Action<double> meter, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var input = new WaveInEvent { WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
        using var audio = new MemoryStream();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var voiced = 0;
        var quiet = 0;
        input.DataAvailable += (_, e) =>
        {
            if (token.IsCancellationRequested) return;
            audio.Write(e.Buffer, 0, e.BytesRecorded);
            double power = 0;
            for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                double value = BitConverter.ToInt16(e.Buffer, i) / 32768d;
                power += value * value;
            }
            var level = Math.Sqrt(power / Math.Max(1, e.BytesRecorded / 2));
            meter(level);
            if (level > .018) { voiced++; quiet = 0; } else quiet++;
            if ((voiced >= 2 && quiet >= 23) || audio.Length >= 960000) Stop();
        };
        input.RecordingStopped += (_, e) =>
        {
            if (e.Exception != null) stopped.TrySetException(e.Exception);
            else stopped.TrySetResult();
            Stop();
        };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        using var registration = limit.Token.Register(Stop);
        input.StartRecording();
        await _stop.Task;
        input.StopRecording();
        await stopped.Task;
        token.ThrowIfCancellationRequested();
        return audio.ToArray();
    }
}
