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
public sealed class IntegrationTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();
    public void Dispose() => _temp.Delete(true);

    [Fact]
    public void RestoredHistoryPreservesLongMarkdown()
    {
        var markdown = "**Ответ**\n\n```text\n" + new string('я', 5000) + "\n```";
        new ConversationStore(_temp.FullName, "markdown").Save("тест", markdown);
        Assert.Equal(markdown, Assert.Single(new ConversationStore(_temp.FullName, "markdown").Recent()).Answer);
    }

    private sealed class Handler(Func<HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(reply());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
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
        Assert.Equal ("готово", response.Text);
        Assert.Equal (2, count);
    }

    [Theory]
    [InlineData("192.88.99.1")]
    [InlineData("[2001::1]")]
    [InlineData("[2002::1]")]
    [InlineData("[64:ff9b::1]")]
    public async Task ReservedAddressesAreRejectedBeforeTransport(string address)
    {
        using var client = new HttpClient(new Handler(() => throw new InvalidOperationException()));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new WebFetchTool(client).ExecuteAsync(JsonSerializer.Serialize(new { url = $"https://{address}/" })));
    }

    [Fact]
    public async Task HtmlIsDecodedAndCleaned()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var client = new HttpClient(new Handler(() => new HttpResponseMessage
        {
            Content = new StringContent("<p>Привет</p><script>ignored</script><p>мир</p>",
                Encoding.GetEncoding(1251), "text/html")
        }));
        var text = await new WebFetchTool(client).ExecuteAsync("""{"url":"https://1.1.1.1/"}""");
        Assert.Equal ("Привет мир", text);
    }

    [Fact]
    public async Task LargeSearchResponseIsRejected()
    {
        using var client = new HttpClient(new Handler(() => new HttpResponseMessage
        {
            Content = new ByteArrayContent(new byte[1_048_577])
        }));
        var provider = new SearXngSearchProvider(client, new Uri("https://example.org"));
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.SearchAsync("test", 1));
    }

    [Fact]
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
            Assert.Equal (0, process.ExitCode);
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

    [Fact]
    public async Task ExpiredWriteIsNotExecuted()
    {
        var clock = new Clock();
        var registry = new ToolRegistry();
        registry.Register(new WriteFileTool(_temp.FullName));
        var agent = new AgentService(new CommandOnlyBrain(), registry, new PermissionService(new RiskClassifier()), clock: clock);
        var pending = await agent.ExecuteToolAsync("code.write_file", """{"path":"test.txt","content":"test"}""", null);
        clock.Now = clock.Now.AddMinutes(6);
        var result = await agent.ConfirmAsync(pending.ConfirmationId!.Value, true);
        Assert.Equal (ToolCallStatus.NotFound, result.Status);
        Assert.False (File.Exists(Path.Combine(_temp.FullName, "test.txt")));
    }

    [Fact]
    public async Task BridgeRejectsUnknownTypesAndAnswersTime()
    {
        using var session = new AnyaAssistant.Runtime.StudioSession(_temp.FullName);
        session.Commands.Add("время", ["время"]);
        var messages = new List<string>();
        using var bridge = new ChatBridge(session, messages.Add, "test");
        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"unknown","text":"время"}""");
        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"ask","text":"время"}""");
        using var response = JsonDocument.Parse(messages.Single());
        Assert.Contains("Местное время", response.RootElement.GetProperty("data").GetProperty("text").GetString()!);
    }

    [Fact]
    public async Task CliLoadsRelativeConfigAndPersistsOnlySelectedSession()
    {
        File.WriteAllText(Path.Combine(_temp.FullName, "test.json"), """{"Session":{"Name":"first"}}""");
        using var json = await RunCli("--config", "test.json", "ask", "время");
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("время", new ConversationStore(_temp.FullName, "first").Recent().Single().Question);
        Assert.Empty(new ConversationStore(_temp.FullName, "second").Recent());
    }

    [Fact]
    public async Task CliAddsListsAndRunsACommandAcrossInvocations()
    {
        using var added = await RunCli("--no-config", "commands", "add", "покажи часы", "время");
        using var alias = await RunCli("--no-config", "commands", "alias", "покажи часы", "часики");
        using var plugin = await RunCli("--no-config", "commands", "add-plugin", "приложение",
            "system.open_app", """{"application":"блокнот"}""");
        using var listed = await RunCli("--no-config", "commands", "list");
        var commands = listed.RootElement.GetProperty("data");
        Assert.Equal("покажи часы", commands[0].GetProperty("phrase").GetString());
        Assert.Equal("system.open_app", commands[1].GetProperty("actions")[0].GetProperty("toolName").GetString());
        using var result = await RunCli("--no-config", "ask", "Часики");
        Assert.Contains("Местное время", result.RootElement.GetProperty("data").GetProperty("text").GetString());
        Assert.True(File.Exists(Path.Combine(_temp.FullName, "commands", "commands.json")));
    }

    private async Task<JsonDocument> RunCli(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "anya-assistant.dll"),
                "--json", "--non-interactive", "--data-dir", _temp.FullName },
            WorkingDirectory = _temp.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("ANYA_")).ToArray())
            start.Environment.Remove(key);
        using var child = Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True (child.ExitCode == 0, await error);
        return JsonDocument.Parse(await output);
    }
}
