using System.Buffers.Binary;
using SherpaOnnx;

namespace AnyaAssistant.UiBridge;

public sealed class Voice : IDisposable
{
    private const string ModelFolder = "sherpa-onnx-streaming-zipformer-small-ru-vosk-int8-2025-08-16";
    private readonly string _directory;
    private readonly Lazy<OnlineRecognizer> _recognizer;
    private readonly Lock _gate = new();
    private bool _disposed;

    public Voice() : this(Path.Combine(AppContext.BaseDirectory, ModelFolder)) { }

    internal Voice(string directory)
    {
        _directory = directory;
        _recognizer = new(CreateRecognizer);
    }

    private string Encoder => Path.Combine(_directory, "encoder.int8.onnx");
    private string Decoder => Path.Combine(_directory, "decoder.onnx");
    private string Joiner => Path.Combine(_directory, "joiner.int8.onnx");
    private string Tokens => Path.Combine(_directory, "tokens.txt");

    public bool Available => File.Exists(Encoder) && File.Exists(Decoder)
        && File.Exists(Joiner) && File.Exists(Tokens);

    private OnlineRecognizer CreateRecognizer()
    {
        var config = new OnlineRecognizerConfig();
        config.EnableEndpoint = 1;
        config.Rule1MinTrailingSilence = 1.2f;
        config.Rule2MinTrailingSilence = 1.2f;
        config.Rule3MinUtteranceLength = 30;
        config.FeatConfig.SampleRate = 16000;
        config.ModelConfig.Provider = "cpu";
        config.ModelConfig.Transducer.Encoder = Encoder;
        config.ModelConfig.Transducer.Decoder = Decoder;
        config.ModelConfig.Transducer.Joiner = Joiner;
        config.ModelConfig.Tokens = Tokens;
        config.ModelConfig.NumThreads = 2;
        return new OnlineRecognizer(config);
    }

    public string Transcribe(byte[] audio)
    {
        ArgumentNullException.ThrowIfNull(audio);
        if (audio.Length == 0) return "";
        var samples = ConvertPcm16(audio);
        if (!Available) throw new InvalidOperationException($"Не найдена модель {ModelFolder}.");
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
