// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge;
using AnyaAssistant.UiBridge.Validation;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class VoiceSettingsTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();
    public VoiceSettingsTests() => TestIsolation.ClearAnyaEnvironment();
    public void Dispose() => _temp.Delete(true);

    [Theory]
    [InlineData("pitch", "-7")]
    [InlineData("volume", "101")]
    [InlineData("maxSeconds", "65")]
    [InlineData("silenceMs", "3001")]
    [InlineData("speed", "\"120\"")]
    [InlineData("microphone", "null")]
    [InlineData("unknown", "true")]
    public void ValidatorRejectsInvalidSettings(string key, string value)
    {
        var settings = JsonSerializer.SerializeToNode(new VoiceSettings(), JsonSerializerOptions.Web)!;
        settings[key] = System.Text.Json.Nodes.JsonNode.Parse(value);
        var raw = JsonSerializer.Serialize(new { channel = "test", id = 1, type = "voiceSave", settings });
        Assert.False(MessageValidator.TryParse(raw, "test", out _));
    }

    [Fact]
    public async Task VoiceSettingsPersistAcrossRestartAndRejectUnlistedModelsAndDevices()
    {
        var recognizer = _temp.CreateSubdirectory("models/sherpa-onnx-streaming-test").FullName;
        foreach (var file in new[] { "encoder.int8.onnx", "decoder.onnx", "joiner.int8.onnx", "tokens.txt" })
            File.WriteAllText(Path.Combine(recognizer, file), "");
        var piper = _temp.CreateSubdirectory("models/vits-piper-test");
        File.WriteAllText(Path.Combine(piper.CreateSubdirectory("espeak-ng-data").FullName, "phontab"), "");
        File.WriteAllText(Path.Combine(piper.FullName, "tokens.txt"), "");
        File.WriteAllText(Path.Combine(piper.FullName, "test.onnx"), "");

        var saved = new VoiceSettings(Recognizer: "user:sherpa-onnx-streaming-test", Speaker: "user:vits-piper-test",
            SilenceMs: 1800, MaxSeconds: 15, Speed: 125, Pitch: -3, Volume: 80);
        using (var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            var messages = new List<string>();
            using var bridge = new ChatBridge(session, messages.Add, "test");
            async Task<string?> Save(VoiceSettings settings)
            {
                var request = JsonSerializer.Serialize(new { id = 1, type = "voiceSave", channel = "test", settings },
                    JsonSerializerOptions.Web);
                await bridge.ReceiveAsync(request);
                using var result = JsonDocument.Parse(messages[^1]);
                return result.RootElement.GetProperty("type").GetString();
            }

            Assert.Equal("reply", await Save(saved));
            Assert.Equal("error", await Save(saved with { Speaker = "user:../outside" }));
            Assert.Equal("error", await Save(saved with { Recognizer = "app:../outside" }));
            Assert.Equal("error", await Save(saved with { Microphone = "missing-microphone" }));
        }

        using var next = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        var replies = new List<string>();
        using var second = new ChatBridge(next, replies.Add, "test");
        await second.ReceiveAsync("""{"channel":"test","id":1,"type":"voiceSettings"}""");
        using var state = JsonDocument.Parse(replies.Single());
        var data = state.RootElement.GetProperty("data");
        Assert.Equal(saved, data.GetProperty("settings").Deserialize<VoiceSettings>(JsonSerializerOptions.Web));
        Assert.Contains(data.GetProperty("speakers").EnumerateArray(), entry =>
            entry.GetProperty("id").GetString() == saved.Speaker && !entry.TryGetProperty("directory", out _));
        await second.ReceiveAsync("""{"channel":"test","id":2,"type":"state"}""");
        using var chat = JsonDocument.Parse(replies[^1]);
        Assert.True(chat.RootElement.GetProperty("data").GetProperty("voice").GetBoolean());
    }

    [Fact]
    public async Task PreviewUsesInstalledWindowsVoiceWithoutSavingChanges()
    {
        if (!OperatingSystem.IsWindows() || WindowsSpeech.List().FirstOrDefault() is not { } installed) return;
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        var messages = new List<string>();
        using var bridge = new ChatBridge(session, messages.Add, "test");
        var settings = new VoiceSettings(Speaker: installed.Id, Pitch: 0);
        var request = JsonSerializer.Serialize(new { id = 1, type = "voicePreview", channel = "test", settings },
            JsonSerializerOptions.Web);
        await bridge.ReceiveAsync(request);
        using var result = JsonDocument.Parse(messages.Single());
        var data = result.RootElement.GetProperty("data");
        Assert.Equal("reply", result.RootElement.GetProperty("type").GetString());
        Assert.Equal(22050, data.GetProperty("rate").GetInt32());
        Assert.Contains(data.GetProperty("audio").GetBytesFromBase64(), sample => sample != 0);
        Assert.False(File.Exists(Path.Combine(_temp.FullName, "voice.json")));
    }
}
