// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;

namespace AnyaAssistant.UiBridge;

[SupportedOSPlatform("windows")]
internal static class WindowsSpeech
{
    private const int SampleRate = 22050;

    internal static VoiceModel[] List()
    {
        try
        {
            using var synthesizer = new SpeechSynthesizer();
            return synthesizer.GetInstalledVoices()
                .Where(voice => voice.Enabled)
                .Select(voice => voice.VoiceInfo)
                .OrderByDescending(voice => IsRussian(voice.Id))
                .Select(voice => new VoiceModel("windows:" + voice.Id, $"Windows · {voice.Description}"))
                .ToArray();
        }
        catch (Exception error) when (error is InvalidOperationException or COMException)
        {
            // Отсутствие SAPI не должно мешать запуску чата и Piper.
            return [];
        }
    }

    private static bool IsRussian(string id) =>
        id.Contains("ruRU", StringComparison.OrdinalIgnoreCase) || id.Contains("ru-ru", StringComparison.OrdinalIgnoreCase);

    internal static (byte[] Audio, int Rate) Generate(string id, string? text, VoiceSettings settings,
        float pitchRatio, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        using var synthesizer = new SpeechSynthesizer();
        var voice = synthesizer.GetInstalledVoices()
            .FirstOrDefault(v => v.Enabled && "windows:" + v.VoiceInfo.Id == id)?.VoiceInfo
            ?? throw new InvalidOperationException("Выбранный голос Windows больше не установлен.");
        synthesizer.SelectVoice(voice.Name);
        synthesizer.Volume = settings.Volume;
        synthesizer.Rate = Math.Clamp((int)MathF.Round(10 * MathF.Log2(settings.Speed / 100f / pitchRatio)), -10, 10);
        synthesizer.SetOutputToAudioStream(buffer,
            new SpeechAudioFormatInfo(SampleRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
        token.ThrowIfCancellationRequested();
        using var registration = token.Register(synthesizer.SpeakAsyncCancelAll);
        synthesizer.Speak(text ?? (IsRussian(voice.Id) ? Speaker.Sample : "Hello! This is my voice."));
        token.ThrowIfCancellationRequested();
        if (buffer.Length == 0) throw new InvalidOperationException("Выберите голос, который поддерживает язык текста.");
        return (buffer.ToArray(), (int)MathF.Round(SampleRate * pitchRatio));
    }
}
