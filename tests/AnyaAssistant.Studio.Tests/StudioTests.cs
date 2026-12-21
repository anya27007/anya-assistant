using Microsoft.Data.Sqlite;
using System.Text.Json;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Runtime;
using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class StudioTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public StudioTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    [Fact]
    public async Task ReviewedWriteRejectsChangesAfterPreview()
    {
        var path = Path.Combine(_temp.FullName,"sample.txt");
        File.WriteAllText(path, "before");
        var writer = new ReviewedWriter(_temp.FullName);
        var preview = writer.PrepareAction("""{"path":"sample.txt","content":"after","overwrite":true}""");
        Assert.Contains("− before", preview.Prompt);
        Assert.Contains("+ after", preview.Prompt);
        File.WriteAllText(path, "external");
        await Assert.ThrowsAsync<IOException>(() => preview.ExecuteAsync(default));
        Assert.Equal("external", File.ReadAllText(path));
    }

    [Fact]
    public async Task UndoRestoresPreviousBytesAndDoesNotOverwriteExternalChanges()
    {
        var path = Path.Combine(_temp.FullName,"sample.txt");
        File.WriteAllText(path, "первая\r\n", System.Text.Encoding.UTF8);
        var before = File.ReadAllBytes(path);
        var writer = new ReviewedWriter(_temp.FullName);
        const string args = """{"path":"sample.txt","content":"second","overwrite":true}""";
        await writer.ExecuteAsync(args);
        await writer.UndoAsync(default);
        Assert.Equal(before, File.ReadAllBytes(path));
        await writer.ExecuteAsync(args);
        File.WriteAllText(path, "third");
        await Assert.ThrowsAsync<IOException>(() => writer.UndoAsync(default));
        Assert.Equal("third", File.ReadAllText(path));
    }

    [Fact]
    public async Task ProfileAndChatsSurviveRestart()
    {
        using (var first = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            await first.Ask("/name Слава", Deny, default);
            await first.Ask("/memory Кратко", Deny, default);
            await first.Ask("/chat Тест", Deny, default);
            first.Commands.Add("время", ["время"]);
            var reply = await first.Ask("время", Deny, default);
            Assert.Contains("system.get_datetime", reply.Actions.Single());
        }
        using var next = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        Assert.Equal(new Profile("Слава","Кратко","Тест"), next.User);
        Assert.Equal("время", next.History.Single().Question);
        await next.Ask("/chat Второй", Deny, default);
        Assert.Empty(next.History);
        Assert.Equal("Тест", next.Chats.Single());
        await next.Ask("/forget", Deny, default);
        Assert.Equal("",next.User.Name);
    }

    [Fact]
    public async Task WriteAndUndoNeedSeparateConfirmations()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        var path = Path.Combine(session.Workspace,"test.txt");
        const string command = "/write test.txt текст";
        await session.Ask(command, Deny, default);
        Assert.False(File.Exists(path));
        await session.Ask(command, Allow, default);
        Assert.Equal("текст", File.ReadAllText(path));
        await session.Ask("/undo", Deny, default);
        Assert.True(File.Exists(path));
        await session.Ask("/undo", Allow, default);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task BridgeRejectsInvalidMessagesWithoutExecutingThem()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");
        foreach (var input in new[] {
            "?", "[]", new string('x', 17000),
            """{"channel":"test","id":1,"type":"ask","text":true}""",
            """{"channel":"test","id":1,"type":"ask","text":"время","extra":1}""",
            """{"channel":"test","id":1,"type":"ask","text":"время","text":"время"}""",
            """{"channel":"bad","id":1,"type":"ask","text":"время"}""" })
            await bridge.ReceiveAsync(input);
        Assert.Empty(messages);
        Assert.Empty(session.History);
    }

    [Fact]
    public async Task DefaultChatHistoryStaysInMemoryButAuditPersists()
    {
        using (var first = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            await first.Ask("привет", Deny, default);
            Assert.Equal(1, first.History.Count);
            first.AuditRejection();
            Assert.Equal(1, first.History.Count);
        }
        using (var next = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            Assert.Empty(next.History);
            Assert.Empty(next.Chats);
        }
        using var db = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = Path.Combine(_temp.FullName, "anya-history.db"), Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Entries WHERE Tool = 'ui.message' AND Status = 'Rejected'";
        Assert.Equal(1L, (long)command.ExecuteScalar()!);
        command.CommandText = "SELECT COUNT(*) FROM Entries WHERE Question = 'привет'";
        Assert.Equal(0L, (long)command.ExecuteScalar()!);
    }

    [Fact]
    public async Task SaveHistoryFlagPersistsDefaultChat()
    {
        Environment.SetEnvironmentVariable("ANYA_SAVE_HISTORY", "1");
        using (var first = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            await first.Ask("привет", Deny, default);
            Assert.Equal(1, first.History.Count);
        }
        using var next = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        Assert.Equal("привет", next.History.Single().Question);
    }

    [Fact]
    public void DataDirectoryPrefersExplicitThenAnyDataThenLegacyThenLocalAppData()
    {
        var defaultDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnyaAssistant");
        Assert.Equal(defaultDir, StudioSession.ResolveDataDirectory());

        Environment.SetEnvironmentVariable("ANYA_STUDIO_DATA", _temp.FullName + "-legacy");
        Assert.Equal(_temp.FullName + "-legacy", StudioSession.ResolveDataDirectory());

        Environment.SetEnvironmentVariable("ANYA_DATA", _temp.FullName + "-data");
        Assert.Equal(_temp.FullName + "-data", StudioSession.ResolveDataDirectory());
        Assert.Equal(_temp.FullName + "-explicit", StudioSession.ResolveDataDirectory(_temp.FullName + "-explicit"));
    }

    [Fact]
    public async Task BridgeStripsControlCharactersFromUiText()
    {
        File.WriteAllText(Path.Combine(_temp.FullName, "profile.json"),
            JsonSerializer.Serialize(new Profile("Сла\u001bва", "", "Основной")));
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");
        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"state"}""");
        var state = messages.Single();
        Assert.False(state.Contains("\\u001B", StringComparison.OrdinalIgnoreCase));
        Assert.False(state.Contains('\u001b'));
        using (var doc = JsonDocument.Parse(state))
            Assert.Equal("Слава", doc.RootElement.GetProperty("data").GetProperty("user").GetProperty("name").GetString());
        Assert.Equal("ab\n\tc", UiText.Clean("a\u0007b\n\tc"));
    }

    [Fact]
    public async Task BridgeCloudMessageSavesSettingsAndRejectsUnknownFields()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");
        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"cloud","provider":"openrouter","endpoint":"","model":"openai/gpt-4o-mini","key":""}""");
        Assert.Contains("openrouter", File.ReadAllText(Path.Combine(_temp.FullName, "cloud.json")));
        Assert.Contains("openai/gpt-4o-mini", File.ReadAllText(Path.Combine(_temp.FullName, "cloud.json")));
        using (var doc = JsonDocument.Parse(messages.Single()))
        {
            Assert.Equal("reply", doc.RootElement.GetProperty("type").GetString());
            Assert.Contains("Ключ API не найден", doc.RootElement.GetProperty("data").GetProperty("text").GetString());
        }

        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"cloud","provider":"openrouter","endpoint":"","model":"openai/gpt-4o-mini","key":"","extra":"x"}""");
        Assert.Single(messages);
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);
    private static Task<bool> Allow(string _) => Task.FromResult(true);
}
