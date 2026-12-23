// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using SherpaOnnx;

namespace AnyaAssistant.UiBridge;

internal sealed class Speaker : IDisposable
{
    internal const string Folder = "vits-piper-ru_RU-irina-medium";
    internal const string Sample = "Привет! Я Аня. Так звучит мой голос.";
    private readonly Lock _gate = new();
    private VoiceSettings _settings = new();
    private VoiceModel? _model;
    private string? _loadedDirectory;
    private OfflineTts? _tts;
    private bool _disposed;

    public Speaker() : this(Path.Combine(AppContext.BaseDirectory, Folder)) { }
    internal Speaker(string directory) => _model = new VoiceModel(Folder, "Ирина", directory);

    internal void Configure(VoiceModel? model, VoiceSettings settings)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _settings = settings;
            _model = model;
            if (model?.Directory != _loadedDirectory) ReleaseModel();
        }
    }

    private void ReleaseModel()
    {
        _tts?.Dispose();
        _tts = null;
        _loadedDirectory = null;
    }

    private static OfflineTts Create(string directory)
    {
        var config = new OfflineTtsConfig();
        config.Model.NumThreads = 2;
        config.Model.Provider = "cpu";
        config.Model.Vits.Model = VoiceCatalog.PiperFile(directory)
            ?? throw new InvalidOperationException("Не найдены файлы выбранного голоса Piper.");
        config.Model.Vits.Tokens = Path.Combine(directory, "tokens.txt");
        config.Model.Vits.DataDir = Path.Combine(directory, "espeak-ng-data");
        return new OfflineTts(config);
    }

    internal (byte[] Audio, int Rate) Generate(string? text, CancellationToken token,
        VoiceModel? previewModel = null, VoiceSettings? previewSettings = null)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            var settings = previewSettings ?? _settings;
            var model = (previewSettings == null ? _model : previewModel)
                ?? throw new InvalidOperationException("Выберите установленный голос в настройках.");
            var pitchRatio = MathF.Pow(2f, settings.Pitch / 12f);
            if (model.Directory is not { } directory)
            {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                return WindowsSpeech.Generate(model.Id, text, settings, pitchRatio, token);
            }
            if (_loadedDirectory != directory) ReleaseModel();
            _tts ??= Create(directory);
            _loadedDirectory = directory;
            token.ThrowIfCancellationRequested();
            // Компенсируем изменение темпа при воспроизведении с другой частотой.
            var clip = _tts.Generate(text ?? Sample, settings.Speed / 100f / pitchRatio, 0);
            try
            {
                token.ThrowIfCancellationRequested();
                var samples = clip.Samples;
                var pcm = new byte[samples.Length * 2];
                for (var i = 0; i < samples.Length; i++)
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2 * i),
                        (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue * (settings.Volume / 100f)));
                return (pcm, (int)MathF.Round(clip.SampleRate * pitchRatio));
            }
            finally { clip.Dispose(); }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            ReleaseModel();
        }
    }
}
