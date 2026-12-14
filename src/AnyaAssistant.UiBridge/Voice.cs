using System.Text.Json;
using Vosk;

namespace AnyaAssistant.UiBridge;

public sealed class Voice : IDisposable
{
    private static readonly string PathToModel = Path.Combine(AppContext.BaseDirectory, "vosk-model-small-ru-0.22");
    private readonly Lazy<Model> _model = new(() =>
    {
        Vosk.Vosk.SetLogLevel(-1);
        return new Model(PathToModel);
    });
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Экземплярный API голосового моста.")]
    public bool Available => Directory.Exists(PathToModel);
    public string Transcribe(byte[] audio)
    {
        using var recognizer = new VoskRecognizer(_model.Value, 16000f);
        var words = new List<string>();
        void Read(string json)
        {
            using var doc = JsonDocument.Parse(json);
            words.Add(doc.RootElement.GetProperty("text").GetString() ?? "");
        }
        foreach (var chunk in audio.Chunk(8000))
            if (recognizer.AcceptWaveform(chunk, chunk.Length)) Read(recognizer.Result());
        Read(recognizer.FinalResult());
        return string.Join(' ', words).Trim();
    }
    public void Dispose() { if (_model.IsValueCreated) _model.Value.Dispose(); }
}
