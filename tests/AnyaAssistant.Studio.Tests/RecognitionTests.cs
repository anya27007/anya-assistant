using AnyaAssistant.UiBridge;
using AnyaAssistant.UiBridge.Handlers;
using NAudio.Wave;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class RecognitionTests
{
    [Fact]
    public void MissingSpeakerFailsBeforeNativeInitialization()
    {
        using var speaker = new Speaker("missing-voice");
        Assert.Throws<InvalidOperationException>(() => speaker.Generate("Привет", default));
    }

    [VoiceModelFact]
    public void SynthesizesRussianSpeech()
    {
        var root = Directory.GetParent(Environment.GetEnvironmentVariable("SHERPA_TEST_VOICE_MODEL")!)!;
        using var speaker = new Speaker(Path.Combine(root.FullName, Speaker.Folder));
        var (pcm, rate) = speaker.Generate("Привет! Я Аня.", default);
        Assert.Equal(4d, 12 * Math.Log2(rate / 22050d), 2);
        Assert.True(pcm.Length > rate);
        Assert.Contains(pcm, b => b != 0);
        var model = new VoiceModel("irina", "Ирина", Path.Combine(root.FullName, Speaker.Folder));
        speaker.Configure(model, new VoiceSettings(Volume: 0, Pitch: 0, Speed: 115));
        var (muted, naturalRate) = speaker.Generate("Привет!", default);
        Assert.Equal(22050, naturalRate);
        Assert.NotEmpty(muted);
        Assert.DoesNotContain(muted, b => b != 0);
    }

    private sealed class VoiceModelFactAttribute : FactAttribute
    {
        public VoiceModelFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SHERPA_TEST_VOICE_MODEL")))
                Skip = "Set SHERPA_TEST_VOICE_MODEL to the extracted streaming model with test_wavs.";
        }
    }

    [VoiceModelFact]
    public async Task StreamsQuietSpeechAndStopsAfterPause()
    {
        var directory = Environment.GetEnvironmentVariable("SHERPA_TEST_VOICE_MODEL")!;
        using var voice = new Voice(directory);
        using var wav = new WaveFileReader(Path.Combine(directory, "test_wavs", "0.wav"));
        var events = new List<string>();
        async IAsyncEnumerable<float[]> Frames()
        {
            var bytes = new byte[1600];
            int read;
            while ((read = await wav.ReadAsync(bytes)) > 0)
            {
                var samples = Voice.ConvertPcm16(bytes.AsSpan(0, read));
                for (var i = 0; i < samples.Length; i++) samples[i] *= .03f;
                yield return samples;
            }
            for (var i = 0; i < 80; i++) yield return new float[800];
            Assert.Fail("No endpoint detected after speech");
        }
        var result = await new VoiceHandler(voice).RecognizeAsync(Frames(),
            (kind, _) => events.Add(kind), default);
        Assert.NotEmpty(result);
        Assert.Equal("partial", events.First());
        Assert.Equal("recognizing", events.Last());
    }

    [Fact]
    public void ConvertsSignedLittleEndianPcm()
    {
        var samples = Voice.ConvertPcm16([0, 128, 0, 0, 0, 64, 255, 127]);
        Assert.Equal(new[] { -1f, 0f, .5f, 32767f / 32768f }, samples);
        Assert.Throws<ArgumentException>(() => Voice.ConvertPcm16([1]));
    }

    [Fact]
    public void IncompleteModelIsUnavailable()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var voice = new Voice(folder.FullName);
            Assert.Empty(voice.Transcribe([]));
            Assert.False(voice.Available);
            Assert.Throws<InvalidOperationException>(() => voice.Transcribe([0, 0]));
            foreach (var name in new[] { "encoder.int8.onnx", "decoder.onnx", "joiner.int8.onnx" })
                File.WriteAllText(Path.Combine(folder.FullName, name), "");
            Assert.False(voice.Available);
            File.WriteAllText(Path.Combine(folder.FullName, "tokens.txt"), "");
            Assert.True(voice.Available);
        }
        finally { folder.Delete(true); }
    }
}
