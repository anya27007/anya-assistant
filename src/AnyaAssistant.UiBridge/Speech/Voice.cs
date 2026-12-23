// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using SherpaOnnx;

namespace AnyaAssistant.UiBridge;

public sealed class Voice : IDisposable
{
    internal const string ModelFolder = "sherpa-onnx-streaming-zipformer-small-ru-vosk-int8-2025-08-16";
    private string? _directory;
    private Lazy<OnlineRecognizer> _recognizer;
    private readonly Lock _gate = new();
    private bool _disposed;

    public Voice() : this(Path.Combine(AppContext.BaseDirectory, ModelFolder)) { }

    internal Voice(string directory)
    {
        _directory = directory;
        _recognizer = new(CreateRecognizer);
    }

    internal VoiceSettings Settings { get; private set; } = new();
    internal string MicrophoneName => Settings.Microphone.Length == 0 ? "Системный" : Settings.Microphone;
    public bool Available => _directory is { } path && IsInstalled(path);

    internal static bool IsInstalled(string path) => File.Exists(Path.Combine(path, "encoder.int8.onnx"))
        && File.Exists(Path.Combine(path, "decoder.onnx")) && File.Exists(Path.Combine(path, "joiner.int8.onnx"))
        && File.Exists(Path.Combine(path, "tokens.txt"));

    // Мост не допускает одновременного выполнения voice и voiceSave.
    internal void Configure(string? directory, VoiceSettings settings)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (directory != _directory || settings.SilenceMs != Settings.SilenceMs ||
                settings.MaxSeconds != Settings.MaxSeconds)
            {
                if (_recognizer.IsValueCreated) _recognizer.Value.Dispose();
                _recognizer = new(CreateRecognizer);
                _directory = directory;
            }
            Settings = settings;
        }
    }

    private OnlineRecognizer CreateRecognizer()
    {
        var path = _directory ?? throw new InvalidOperationException("Не установлена модель распознавания речи.");
        var config = new OnlineRecognizerConfig();
        config.EnableEndpoint = 1;
        config.Rule1MinTrailingSilence = Settings.SilenceMs / 1000f;
        config.Rule2MinTrailingSilence = Settings.SilenceMs / 1000f;
        config.Rule3MinUtteranceLength = Settings.MaxSeconds;
        config.FeatConfig.SampleRate = 16000;
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.Transducer.Encoder = Path.Combine(path, "encoder.int8.onnx");
        config.ModelConfig.Transducer.Decoder = Path.Combine(path, "decoder.onnx");
        config.ModelConfig.Transducer.Joiner = Path.Combine(path, "joiner.int8.onnx");
        config.ModelConfig.Tokens = Path.Combine(path, "tokens.txt");
        config.ModelConfig.NumThreads = 2;
        return new OnlineRecognizer(config);
    }

    public string Transcribe(byte[] audio)
    {
        ArgumentNullException.ThrowIfNull(audio);
        if (audio.Length == 0) return "";
        var samples = ConvertPcm16(audio);
        if (!Available) throw new InvalidOperationException("Не установлена модель распознавания речи.");
        using var stream = OpenStream();
        Accept(stream, samples);
        return Finish(stream);
    }

    internal OnlineStream OpenStream()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _recognizer.Value.CreateStream();
        }
    }

    internal bool IsEndpoint(OnlineStream stream)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _recognizer.Value.IsEndpoint(stream);
        }
    }

    internal string Accept(OnlineStream stream, float[] samples, bool final = false)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            stream.AcceptWaveform(16000, samples);
            if (final) stream.InputFinished();
            var recognizer = _recognizer.Value;
            while (recognizer.IsReady(stream)) recognizer.Decode(stream);
            return recognizer.GetResult(stream).Text.Trim();
        }
    }

    // Дополняем последний неполный блок тишиной после ручной остановки.
    internal string Finish(OnlineStream stream) => Accept(stream, new float[8000], final: true);

    internal static float[] ConvertPcm16(ReadOnlySpan<byte> audio)
    {
        if (audio.Length % 2 != 0) throw new ArgumentException("Неполный отсчёт PCM16.", nameof(audio));
        var samples = new float[audio.Length / 2];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(audio[(2 * i)..]) / 32768f;
        return samples;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_recognizer.IsValueCreated) _recognizer.Value.Dispose();
        }
    }
}
