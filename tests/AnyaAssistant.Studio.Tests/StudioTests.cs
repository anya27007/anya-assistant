using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;
using AnyaAssistant.Studio;

namespace AnyaAssistant.Studio.Tests;

[TestClass]
public sealed class StudioTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();
    public void Dispose() => _temp.Delete(true);

    [TestMethod]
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
        Assert.AreEqual("external", File.ReadAllText(path));
    }

    [TestMethod]
    public async Task UndoRestoresPreviousBytesAndDoesNotOverwriteExternalChanges()
    {
        var path = Path.Combine(_temp.FullName,"sample.txt");
        File.WriteAllText(path, "первая\r\n", System.Text.Encoding.UTF8);
        var before = File.ReadAllBytes(path);
        var writer = new ReviewedWriter(_temp.FullName);
        const string args = """{"path":"sample.txt","content":"second","overwrite":true}""";
        await writer.ExecuteAsync(args);
        await writer.UndoAsync(default);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
        await writer.ExecuteAsync(args);
        File.WriteAllText(path, "third");
        await Assert.ThrowsAsync<IOException>(() => writer.UndoAsync(default));
        Assert.AreEqual("third", File.ReadAllText(path));
    }

    [TestMethod]
    public async Task ProfileAndChatsSurviveRestart()
    {
        using (var first = new StudioSession(_temp.FullName))
        {
            await first.Ask("/name Слава", Deny, default);
            await first.Ask("/memory Кратко", Deny, default);
            await first.Ask("/chat Тест", Deny, default);
            var reply = await first.Ask("время", Deny, default);
            Assert.Contains("system.get_datetime", reply.Actions.Single());
        }
        using var next = new StudioSession(_temp.FullName);
        Assert.AreEqual(new Profile("Слава","Кратко","Тест"), next.User);
        Assert.AreEqual("время", next.History.Single().Question);
        await next.Ask("/chat Второй", Deny, default);
        Assert.IsEmpty(next.History);
        Assert.AreEqual("Тест", next.Chats.Single());
        await next.Ask("/forget", Deny, default);
        Assert.AreEqual("",next.User.Name);
    }

    [TestMethod]
    public async Task WriteAndUndoNeedSeparateConfirmations()
    {
        using var session = new StudioSession(_temp.FullName);
        var path = Path.Combine(session.Workspace,"test.txt");
        const string command = "/write test.txt текст";
        await session.Ask(command, Deny, default);
        Assert.IsFalse(File.Exists(path));
        await session.Ask(command, Allow, default);
        Assert.AreEqual("текст", File.ReadAllText(path));
        await session.Ask("/undo", Deny, default);
        Assert.IsTrue(File.Exists(path));
        await session.Ask("/undo", Allow, default);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public async Task LocalServerSharesTheEmbeddedPageAndCommandApi()
    {
        await using var app = StudioWeb.Create(data: _temp.FullName);
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            Assert.Contains("Аня", await client.GetStringAsync("/"));
            client.DefaultRequestHeaders.Add("X-Anya", "studio");
            client.DefaultRequestHeaders.Add("Origin", app.Urls.Single());
            using var response = await client.PostAsync("/api/ask",
                new StringContent("""{"text":"время"}""", System.Text.Encoding.UTF8, "application/json"));
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Contains("Местное время", json.RootElement.GetProperty("text").GetString()!);
        }
        finally { await app.StopAsync(); }
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);
    private static Task<bool> Allow(string _) => Task.FromResult(true);
}
