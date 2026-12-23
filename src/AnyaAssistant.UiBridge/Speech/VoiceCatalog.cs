// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Serialization;

namespace AnyaAssistant.UiBridge;

// В WebUI передаются только идентификаторы из каталога, не пути для загрузки ONNX.
internal sealed record VoiceModel(string Id, string Name, [property: JsonIgnore] string? Directory = null);

internal sealed class VoiceCatalog
{
    private const string PiperPrefix = "vits-piper-";
    private const string StreamPrefix = "sherpa-onnx-streaming-";

    public List<VoiceModel> Recognizers { get; } = [];
    public List<VoiceModel> Speakers { get; } = [];

    internal VoiceCatalog(string modelsDirectory)
    {
        Scan(AppContext.BaseDirectory, "app:");
        Scan(modelsDirectory, "user:");
        if (OperatingSystem.IsWindows()) Speakers.AddRange(WindowsSpeech.List());
    }

    private void Scan(string root, string source)
    {
        if (!Directory.Exists(root)) return;
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var path in Directory.EnumerateDirectories(root, "*", options).Order(StringComparer.Ordinal))
        {
            var folder = Path.GetFileName(path);
            if (folder.StartsWith(PiperPrefix, StringComparison.Ordinal) && PiperFile(path) != null)
            {
                var name = folder == Speaker.Folder ? "Ирина" : folder[PiperPrefix.Length..];
                var model = new VoiceModel(source + folder, $"Piper · {name}", path);
                if (folder == Speaker.Folder && source == "app:") Speakers.Insert(0, model);
                else Speakers.Add(model);
            }
            if (folder.StartsWith(StreamPrefix, StringComparison.Ordinal) && Voice.IsInstalled(path))
            {
                var name = folder == Voice.ModelFolder ? "Zipformer · Русский" : folder[StreamPrefix.Length..];
                var model = new VoiceModel(source + folder, name, path);
                if (folder == Voice.ModelFolder && source == "app:") Recognizers.Insert(0, model);
                else Recognizers.Add(model);
            }
        }
    }

    internal static string? PiperFile(string directory)
    {
        if (!File.Exists(Path.Combine(directory, "tokens.txt")) ||
            !File.Exists(Path.Combine(directory, "espeak-ng-data", "phontab"))) return null;
        var folder = Path.GetFileName(directory);
        if (!folder.StartsWith(PiperPrefix, StringComparison.Ordinal)) return null;
        var file = Path.Combine(directory, folder[PiperPrefix.Length..] + ".onnx");
        return File.Exists(file) ? file : null;
    }

    internal VoiceModel? Recognizer(string id) =>
        id.Length == 0 ? Recognizers.FirstOrDefault() : Recognizers.Find(model => model.Id == id);

    internal VoiceModel? SpeakerModel(string id) =>
        id.Length == 0 ? Speakers.FirstOrDefault() : Speakers.Find(model => model.Id == id);
}
