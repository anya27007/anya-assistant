using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.Cloud;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Brains.Local;
using AnyaAssistant.Infrastructure.Persistence;
using AnyaAssistant.Plugins.Code.Tools;
using AnyaAssistant.Plugins.System.Tools;
using AnyaAssistant.Plugins.Web.Tools;
using AnyaAssistant.UiBridge;

namespace AnyaAssistant.Cli.Tests;

[TestClass]
public sealed class IntegrationTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();
    public void Dispose() => _temp.Delete(true);

    private sealed class Handler(Func<HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(reply());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ModelsRetryAndParseFencedJson(bool cloud)
    {
        var count = 0;
        var message = new { content = "```json\n{\"text\":\"готово\"}\n```" };
        using var client = new HttpClient(new Handler(() => ++count == 1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : new HttpResponseMessage { Content = new StringContent(cloud
                ? JsonSerializer.Serialize(new { choices = new[] { new { message } } })
                : JsonSerializer.Serialize(new { message })) }));
        IBrain brain = cloud ? new CloudOpenAiCompatibleBrain(client, new Uri("https://example.org/"), "test", "test")
            : new LocalOllamaBrain(client, "test");
        var response = await brain.ProcessAsync(new BrainRequest { Message = "тест" });
        Assert.AreEqual("готово", response.Text);
        Assert.AreEqual(2, count);
    }

    [TestMethod]
    [DataRow("192.88.99.1")]
    [DataRow("[2001::1]")]
    [DataRow("[2002::1]")]
    [DataRow("[64:ff9b::1]")]
    public async Task ReservedAddressesAreRejectedBeforeTransport(string address)
    {
        using var client = new HttpClient(new Handler(() => throw new AssertFailedException()));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new WebFetchTool(client).ExecuteAsync(JsonSerializer.Serialize(new { url = $"https://{address}/" })));
    }

    [TestMethod]
    public async Task HtmlIsDecodedAndCleaned()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var client = new HttpClient(new Handler(() => new HttpResponseMessage
        {
            Content = new StringContent("<p>Привет</p><script>ignored</script><p>мир</p>",
                Encoding.GetEncoding(1251), "text/html")
        }));
        var text = await new WebFetchTool(client).ExecuteAsync("""{"url":"https://1.1.1.1/"}""");
        Assert.AreEqual("Привет мир", text);
    }

    [TestMethod]
    public async Task LargeSearchResponseIsRejected()
    {
        using var client = new HttpClient(new Handler(() => new HttpResponseMessage
        {
            Content = new ByteArrayContent(new byte[1_048_577])
        }));
        var provider = new SearXngSearchProvider(client, new Uri("https://example.org"));
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.SearchAsync("test", 1));
    }

    [TestMethod]
    public async Task RecursiveToolsSkipLinkedDirectories()
    {
        var root = _temp.CreateSubdirectory("workspace").FullName;
        var other = _temp.CreateSubdirectory("other").FullName;
        File.WriteAllText(Path.Combine(other, "outside.txt"), "outside");
        var link = Path.Combine(root, "junction");
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c mklink /J workspace\\junction other")
                { WorkingDirectory = _temp.FullName, CreateNoWindow = true })!;
            await process.WaitForExitAsync();
            Assert.AreEqual(0, process.ExitCode);
        }
        else Directory.CreateSymbolicLink(link, other);
        try
        {
            var listing = await new ListFilesTool(root).ExecuteAsync("""{"recursive":true}""");
            var matches = await new SearchFilesTool(root).ExecuteAsync("""{"query":"outside"}""");
            Assert.DoesNotContain("junction", listing);
            Assert.DoesNotContain("outside", matches);
        }
        finally { Directory.Delete(link); }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [TestMethod]
    public async Task ExpiredWriteIsNotExecuted()
    {
        var clock = new Clock();
        var registry = new ToolRegistry();
        registry.Register(new WriteFileTool(_temp.FullName));
        var agent = new AgentService(new CommandOnlyBrain(), registry, new PermissionService(new RiskClassifier()), clock: clock);
        var pending = await agent.ExecuteToolAsync("code.write_file", """{"path":"test.txt","content":"test"}""", null);
        clock.Now = clock.Now.AddMinutes(6);
        var result = await agent.ConfirmAsync(pending.ConfirmationId!.Value, true);
        Assert.AreEqual(ToolCallStatus.NotFound, result.Status);
        Assert.IsFalse(File.Exists(Path.Combine(_temp.FullName, "test.txt")));
    }

    [TestMethod]
    public async Task BridgeRejectsUnknownTypesAndAnswersTime()
    {
        var registry = new ToolRegistry();
        registry.Register(new GetDateTimeTool());
        var agent = new AgentService(new CommandOnlyBrain(), registry, new PermissionService(new RiskClassifier()));
        var messages = new List<string>();
        var bridge = new ChatBridge(agent, messages.Add);
        await bridge.ReceiveAsync("""{"type":"unknown","text":"время"}""");
        await bridge.ReceiveAsync("""{"type":"ask","text":"время"}""");
        using var response = JsonDocument.Parse(messages.Single());
        Assert.Contains("Местное время", response.RootElement.GetProperty("text").GetString()!);
    }

    [TestMethod]
    public async Task CliLoadsRelativeConfigAndPersistsOnlySelectedSession()
    {
        File.WriteAllText(Path.Combine(_temp.FullName, "test.json"), """{"Session":{"Name":"first"}}""");
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "anya-assistant.dll"),
                "--json", "--non-interactive", "--config", "test.json", "--data-dir", _temp.FullName, "ask", "время" },
            WorkingDirectory = _temp.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("ANYA_")).ToArray())
            start.Environment.Remove(key);
        using var child = Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.AreEqual(0, child.ExitCode, await error);
        using var json = JsonDocument.Parse(await output);
        Assert.IsTrue(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.AreEqual("время", new ConversationStore(_temp.FullName, "first").Recent().Single().Question);
        Assert.IsEmpty(new ConversationStore(_temp.FullName, "second").Recent());
    }
}
