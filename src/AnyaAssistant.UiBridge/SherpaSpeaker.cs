// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using SherpaOnnx;

namespace AnyaAssistant.UiBridge;

internal sealed class Speaker(string directory) : IDisposable
{
    internal const string Folder = "vits-piper-ru_RU-irina-medium";
    private const float PitchSemitones = 4f;
    private static readonly float PitchRatio = MathF.Pow(2f, PitchSemitones / 12f);
    private readonly Lock _gate = new();
    private OfflineTts? _tts;
    private bool _disposed;

    public Speaker() : this(Path.Combine(AppContext.BaseDirectory, Folder)) { }

    private OfflineTts Create()
    {
        var config = new OfflineTtsConfig();
        config.Model.NumThreads = 2;
        config.Model.Provider = "cpu";
        config.Model.Vits.Model = Path.Combine(directory, "ru_RU-irina-medium.onnx");
        config.Model.Vits.Tokens = Path.Combine(directory, "tokens.txt");
        config.Model.Vits.DataDir = Path.Combine(directory, "espeak-ng-data");
        if (!File.Exists(config.Model.Vits.Model) || !File.Exists(config.Model.Vits.Tokens)
            || !File.Exists(Path.Combine(config.Model.Vits.DataDir, "phontab")))
            throw new InvalidOperationException("Не установлена модель озвучивания Ирина.");
        return new OfflineTts(config);
    }

    internal (byte[] Audio, int Rate) Generate(string text, CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            _tts ??= Create();
            token.ThrowIfCancellationRequested();
            // Синтезируем медленнее, чтобы при повышении тона сохранить темп речи.
            var clip = _tts.Generate(text, 1f / PitchRatio, 0);
            try
            {
                token.ThrowIfCancellationRequested();
                var samples = clip.Samples;
                var pcm = new byte[samples.Length * 2];
                for (var i = 0; i < samples.Length; i++)
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2 * i),
                        (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue));
                return (pcm, (int)MathF.Round(clip.SampleRate * PitchRatio));
            }
            finally { clip.Dispose(); }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _tts?.Dispose();
            _tts = null;
        }
    }
}
