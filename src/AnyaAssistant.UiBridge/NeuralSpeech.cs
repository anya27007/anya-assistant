using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;

namespace AnyaAssistant.UiBridge;

internal sealed record SpeechClip(byte[] Audio, int Rate, string Speaker);

internal sealed class NeuralSpeech : IDisposable
{
    private readonly string _folder;
    private readonly string _python;
    private readonly string _model;
    private readonly object _sync = new();
    private Process? _process;
    private bool _disposed;
    private string Preference => Path.Combine(_folder, "voice.txt");
    public bool Available => File.Exists(_python) && File.Exists(_model);
    public string Selected { get; private set; }

    public NeuralSpeech(string? folder = null)
    {
        _folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AnyaStudio", "voices", "silero-v5_6");
        _python = Path.Combine(_folder, "env", "Scripts", "python.exe");
        _model = Path.Combine(_folder, "v5_6_ru.pt");
        Selected = Available ? "kseniya" : "windows";
        if (Available && File.Exists(Preference))
        {
            var value = File.ReadAllText(Preference).Trim();
            if (IsSupported(value)) Selected = value;
        }
    }

    public static bool IsSupported(string? value) => value is "kseniya" or "xenia" or "baya" or "windows";

    public void Select(string value)
    {
        if (!Available || !IsSupported(value)) throw new ArgumentException("Голос недоступен.");
        File.WriteAllText(Preference, value);
        Selected = value;
    }

    private Process Worker()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_process is { HasExited: false }) return _process;
            _process?.Dispose();
            using var reader = new StreamReader(typeof(NeuralSpeech).Assembly.GetManifestResourceStream("silero.py")!);
            var start = new ProcessStartInfo(_python)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = _folder,
                RedirectStandardInput = true, RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "-I", "-X", "utf8", "-c", reader.ReadToEnd(), _model }
            };
            // The speech engine needs neither cloud credentials nor session settings.
            foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("ANYA_", StringComparison.OrdinalIgnoreCase)).ToArray())
                start.Environment.Remove(key);
            _process = Process.Start(start) ?? throw new IOException("Синтез речи недоступен.");
            _process.BeginErrorReadLine();
            return _process;
        }
    }

    // ChatBridge serializes speech requests. Keep one model loaded across replies.
    public async Task<SpeechClip> RenderAsync(string text, CancellationToken token)
    {
        var speaker = Selected;
        if (speaker != "windows" && Available)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            try
            {
                var worker = Worker();
                await worker.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { text, speaker }).AsMemory(), timeout.Token);
                var stream = worker.StandardOutput.BaseStream;
                var header = new byte[4];
                await stream.ReadExactlyAsync(header, timeout.Token);
                var size = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (size is < 2 or > 5760000 || size % 2 != 0) throw new InvalidDataException();
                var audio = new byte[size];
                await stream.ReadExactlyAsync(audio, timeout.Token);
                return new(audio, 24000, speaker);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException
                or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Stop();
            }
        }
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return new(Speaker.Render(text), 22050, "windows");
    }

    private void Stop()
    {
        lock (_sync)
        {
            if (_process == null) return;
            try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            finally { _process.Dispose(); _process = null; }
        }
    }

    public void Dispose()
    {
        lock (_sync) _disposed = true;
        Stop();
    }
}
