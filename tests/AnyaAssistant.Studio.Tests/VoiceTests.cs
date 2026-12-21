using System.Text;
using System.Text.Json;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Runtime;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class VoiceTests : IDisposable
{
    [Fact]
    public void BrightVoiceShortensPcmAndPreservesSilence()
    {
        var output = AnyaAssistant.UiBridge.VoiceStyle.Apply(new byte[22050 * 2]);
        Assert.Equal(0, output.Length % 2);
        Assert.Equal(1 / 1.10, output.Length / 44100d, .0001);
        Assert.True(output.All(value => value == 0));
    }

    [Fact]
    public void BrightVoicePreservesAudibleSignal()
    {
        var input = Enumerable.Range(0, 22050)
            .SelectMany(i => BitConverter.GetBytes((short)(12000 * Math.Sin(2 * Math.PI * i / 100)))).ToArray();
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(
            AnyaAssistant.UiBridge.VoiceStyle.Apply(input));
        int rises = 0;
        for (int i = 1; i < samples.Length; i++)
            if (samples[i-1] <= 0 && samples[i] > 0) rises++;
        Assert.True(rises is >= 219 and <= 222);
    }

    [Fact]
    public void NeuralVoiceRequiresInstalledPackageAndRemembersSelection()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var missing = new AnyaAssistant.UiBridge.NeuralSpeech(folder.FullName);
            Assert.Equal("windows", missing.Selected);
            var scripts = folder.CreateSubdirectory("env").CreateSubdirectory("Scripts");
            File.WriteAllBytes(Path.Combine(scripts.FullName, "python.exe"), []);
            File.WriteAllBytes(Path.Combine(folder.FullName, "v5_6_ru.pt"), []);
            using var installed = new AnyaAssistant.UiBridge.NeuralSpeech(folder.FullName);
            Assert.Equal("kseniya", installed.Selected);
            installed.Select("baya");
            Assert.Throws<ArgumentException>(() => installed.Select("../test"));
            using var reopened = new AnyaAssistant.UiBridge.NeuralSpeech(folder.FullName);
            Assert.Equal("baya", reopened.Selected);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task BridgeRejectsUnexpectedSpeaker()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var session = new StudioSession(folder.FullName);
            var messages = new List<string>();
            using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");
            await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"selectVoice","speaker":"unknown"}""");
            await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"selectVoice","speaker":"xenia","other":1}""");
            Assert.Empty(messages);
        }
        finally { folder.Delete(true); }
    }

    public VoiceTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose() => TestIsolation.ClearAnyaEnvironment();

    private sealed class StreamHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage { Content = new StringContent(body, Encoding.UTF8) });
    }

    private sealed class CapturingHandler(string body, List<string> requests) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            requests.Add(await request.Content!.ReadAsStringAsync(token));
            return new HttpResponseMessage { Content = new StringContent(body, Encoding.UTF8) };
        }
    }

    [Fact]
    public async Task RepliesStreamOnlyVisibleContent()
    {
        const string data = """
            {"message":{"thinking":"internal"},"done":false}
            {"message":{"content":"При"},"done":false}
            {"message":{"content":"вет!"},"done":true}
            """;
        using var client = new HttpClient(new StreamHandler(data)) { BaseAddress = new Uri("http://localhost/") };
        var chunks = new List<string>();
        var output = await LiveChat.Stream(client, "тест", new Profile(), [], chunk =>
        {
            chunks.Add(chunk);
            return Task.CompletedTask;
        }, default);
        Assert.Equal(new[] { "При", "вет!" }, chunks);
        Assert.Equal("Привет!", output);
    }

    [Fact]
    public async Task BrokenStreamDoesNotCountAsCompletedReply()
    {
        using var client = new HttpClient(new StreamHandler("""{"message":{"content":"часть"}}"""))
            { BaseAddress = new Uri("http://localhost/") };
        await Assert.ThrowsAsync<IOException>(() => LiveChat.Stream(client, "тест", new Profile(), [], null, default));
    }

    [Fact]
    public async Task RegisteredVoiceCommandsBypassModel()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var session = new StudioSession(folder.FullName, catalog: new EmptyCatalog());
            session.Commands.Add("привет а не сколько сейчас времени", ["время"]);
            var reply = await session.Ask("привет а не сколько сейчас времени", _ => Task.FromResult(false), default);
            Assert.Contains("Местное время", reply.Text);
            Assert.Equal(1, reply.Actions.Length);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("прочитай заметки", false)]
    [InlineData("/agent распечатай список", true)]
    [InlineData("расскажи сказку", false)]
    [InlineData("вызови sample.hello", false)]
    public void ToolRouting(string message, bool expected)
        => Assert.Equal(expected, LiveChat.NeedsTools(message, ["sample.hello"]));

    [Theory]
    [InlineData("gpt-oss:20b", true)]
    [InlineData("GPT-OSS:120b", true)]
    [InlineData("llama3.2:3b", false)]
    [InlineData("qwen3:8b", false)]
    [InlineData("", false)]
    public void SupportsThinkingOnlyForGptOss(string model, bool expected)
        => Assert.Equal(expected, LiveChat.SupportsThinking(model));

    [Fact]
    public async Task StreamSendsThinkOnlyForGptOss()
    {
        var requests = new List<string>();
        using var client = new HttpClient(new CapturingHandler(
            """{"message":{"content":"ок"},"done":true}""", requests)) { BaseAddress = new Uri("http://localhost/") };
        await LiveChat.Stream(client, "тест", new Profile(), [], null, default, "gpt-oss:20b");
        await LiveChat.Stream(client, "тест", new Profile(), [], null, default, "llama3.2:3b");
        using (var doc = JsonDocument.Parse(requests[0]))
            Assert.Equal("low", doc.RootElement.GetProperty("think").GetString());
        using (var doc = JsonDocument.Parse(requests[1]))
            Assert.False(doc.RootElement.TryGetProperty("think", out _));
    }
}
