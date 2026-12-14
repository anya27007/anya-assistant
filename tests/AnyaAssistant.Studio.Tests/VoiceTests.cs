using System.Text;
using AnyaAssistant.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Studio.Tests;

[TestClass]
public sealed class VoiceTests
{
    [TestMethod]
    public void BrightVoiceShortensPcmAndPreservesSilence()
    {
        var output = AnyaAssistant.UiBridge.VoiceStyle.Apply(new byte[22050 * 2]);
        Assert.AreEqual(0, output.Length % 2);
        Assert.AreEqual(1 / 1.10, output.Length / 44100d, .0001);
        Assert.IsTrue(output.All(value => value == 0));
    }

    [TestMethod]
    public void BrightVoicePreservesAudibleSignal()
    {
        var input = Enumerable.Range(0, 22050)
            .SelectMany(i => BitConverter.GetBytes((short)(12000 * Math.Sin(2 * Math.PI * i / 100)))).ToArray();
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(
            AnyaAssistant.UiBridge.VoiceStyle.Apply(input));
        int rises = 0;
        for (int i = 1; i < samples.Length; i++)
            if (samples[i-1] <= 0 && samples[i] > 0) rises++;
        Assert.IsTrue(rises is >= 219 and <= 222);
    }

    [TestMethod]
    public void NeuralVoiceRequiresInstalledPackageAndRemembersSelection()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var missing = new AnyaAssistant.UiBridge.NeuralSpeech(folder.FullName);
            Assert.AreEqual("windows", missing.Selected);
            var scripts = folder.CreateSubdirectory("env").CreateSubdirectory("Scripts");
            File.WriteAllBytes(Path.Combine(scripts.FullName, "python.exe"), []);
            File.WriteAllBytes(Path.Combine(folder.FullName, "v5_6_ru.pt"), []);
            using var installed = new AnyaAssistant.UiBridge.NeuralSpeech(folder.FullName);
            Assert.AreEqual("kseniya", installed.Selected);
            installed.Select("baya");
            Assert.Throws<ArgumentException>(() => installed.Select("../test"));
            using var reopened = new AnyaAssistant.UiBridge.NeuralSpeech(folder.FullName);
            Assert.AreEqual("baya", reopened.Selected);
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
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
            Assert.IsEmpty(messages);
        }
        finally { folder.Delete(true); }
    }

    private sealed class StreamHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage { Content = new StringContent(body, Encoding.UTF8) });
    }

    [TestMethod]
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
        CollectionAssert.AreEqual(new[] { "При", "вет!" }, chunks);
        Assert.AreEqual("Привет!", output);
    }

    [TestMethod]
    public async Task BrokenStreamDoesNotCountAsCompletedReply()
    {
        using var client = new HttpClient(new StreamHandler("""{"message":{"content":"часть"}}"""))
            { BaseAddress = new Uri("http://localhost/") };
        await Assert.ThrowsAsync<IOException>(() => LiveChat.Stream(client, "тест", new Profile(), [], null, default));
    }

    [TestMethod]
    public async Task CommonVoiceCommandsBypassModel()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var session = new StudioSession(folder.FullName);
            var reply = await session.Ask("привет а не сколько сейчас времени", _ => Task.FromResult(false), default);
            Assert.Contains("Местное время", reply.Text);
            Assert.AreEqual(1, reply.Actions.Length);
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
    [DataRow("прочитай заметки", true)]
    [DataRow("/agent распечатай список", true)]
    [DataRow("расскажи сказку", false)]
    [DataRow("вызови sample.hello", true)]
    public void ToolRouting(string message, bool expected)
        => Assert.AreEqual(expected, LiveChat.NeedsTools(message, ["sample.hello"]));
}
