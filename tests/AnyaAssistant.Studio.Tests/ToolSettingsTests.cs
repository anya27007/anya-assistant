// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class ToolSettingsTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public ToolSettingsTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    private StudioSession Open() => new(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());

    [Fact]
    public async Task ToggleIsValidatedAndFiltersCommandsAndExecution()
    {
        using var session = Open();
        session.Commands.Add("часы", ["время"]);
        var messages = new List<string>();
        using var bridge = new ChatBridge(session, messages.Add, "test");
        await bridge.ReceiveAsync("""{"channel":"test","type":"toolSettings","id":1}""");
        using (var response = JsonDocument.Parse(Assert.Single(messages)))
        {
            var plugins = response.RootElement.GetProperty("data").GetProperty("plugins");
            var system = plugins.EnumerateArray().Single(p => p.GetProperty("id").GetString() == "anya.system");
            Assert.True(system.GetProperty("enabled").GetBoolean());
            Assert.Contains(system.GetProperty("tools").EnumerateArray(), t => t.GetProperty("name").GetString() == ToolNames.GetDateTime);
        }
        messages.Clear();
        await bridge.ReceiveAsync("""{"channel":"test","type":"toolToggle","target":"tool","id":2,"name":"system.get_datetime","enabled":"false"}""");
        await bridge.ReceiveAsync("""{"channel":"test","type":"toolToggle","target":"tool","id":3,"name":"system.get_datetime","enabled":false,"extra":42}""");
        Assert.Empty(messages);
        Assert.Contains(ToolNames.GetDateTime, session.Tools);
        await bridge.ReceiveAsync("""{"channel":"test","type":"toolToggle","target":"tool","id":4,"name":"system.get_datetime","enabled":false}""");
        Assert.Single(messages);
        Assert.DoesNotContain(ToolNames.GetDateTime, session.Tools);
        Assert.DoesNotContain(session.Commands.GetTools(), tool => tool.Name == ToolNames.GetDateTime);
        Assert.Empty((await session.Ask("часы", Deny, default)).Actions);
        Assert.Throws<ArgumentException>(() => session.Commands.Add("сколько времени", ["время"]));
        session.SetEnabled("tool", ToolNames.GetDateTime, true);
        Assert.Contains("Местное время", (await session.Ask("часы", Deny, default)).Text);
    }

    [Fact]
    public async Task ManualToolRunValidatesSchemaAndHonorsTheUserDecision()
    {
        using var session = Open();
        var messages = new List<string>();
        using var bridge = new ChatBridge(session, messages.Add, "test");
        Task Run(int id, string name, string arguments) => bridge.ReceiveAsync(JsonSerializer.Serialize(
            new { channel = "test", type = "toolRun", id, name, arguments }));

        await Run(1, ToolNames.GetDateTime, "[]");
        await Run(2, ToolNames.GetDateTime, """{"a":1,"a":2}""");
        Assert.Empty(messages);
        await Run(3, ToolNames.GetDateTime, "{}");
        Assert.Contains("Executed", Assert.Single(messages));
        await Run(4, ToolNames.WriteFile, "{}");
        Assert.Contains("Failed", messages[^1]);
        var write = Run(5, ToolNames.WriteFile, """{"path":"demo.txt","content":"отмена","overwrite":true}""");
        using var request = JsonDocument.Parse(messages[^1]);
        Assert.Equal("confirm", request.RootElement.GetProperty("type").GetString());
        var key = request.RootElement.GetProperty("data").GetProperty("key").GetGuid();
        await bridge.ReceiveAsync(JsonSerializer.Serialize(new { channel = "test", type = "decision", id = 5, key, allow = false }));
        await write;
        Assert.Contains("Denied", messages[^1]);
        Assert.False(File.Exists(Path.Combine(session.Workspace, "demo.txt")));
        session.SetEnabled("tool", ToolNames.GetDateTime, false);
        await Run(6, ToolNames.GetDateTime, "{}");
        Assert.Contains("NotFound", messages[^1]);
    }

    [Fact]
    public void PluginToggleRestoresOnlyPreviouslyEnabledToolsAndProviders()
    {
        using (var first = Open())
        {
            first.ConfigureSearch("bing", null);
            first.SetEnabled("tool", ToolNames.WebFetch, false);
            first.SetEnabled("plugin", "anya.web", false);
            Assert.DoesNotContain(ToolNames.WebSearch, first.Tools);
            Assert.Null(first.SearchInfo);
            Assert.Empty(first.SearchProviders);
            Assert.Throws<InvalidOperationException>(() => first.SetEnabled("tool", ToolNames.WebFetch, true));
        }
        using (var next = Open())
        {
            var disabled = next.ToolSettings.Plugins.Single(p => p.Id == "anya.web");
            Assert.False(disabled.Enabled);
            Assert.Empty(disabled.Tools); // Сборка не загружена.
            Assert.Empty(next.SearchProviders);
            next.SetEnabled("plugin", "anya.web", true);
            Assert.Equal("bing", next.SearchInfo?.Provider);
            Assert.Contains(ToolNames.WebSearch, next.Tools);
            Assert.DoesNotContain(ToolNames.WebFetch, next.Tools);
        }
        using var last = Open();
        Assert.Contains(ToolNames.WebSearch, last.Tools);
        Assert.DoesNotContain(ToolNames.WebFetch, last.Tools);
    }

    [Fact]
    public async Task ReenabledWriterStillRequiresPermissionAndDisabledWriterCannotUndo()
    {
        using (var first = Open()) first.SetEnabled("plugin", "anya.code", false);
        using var session = Open();
        Assert.Contains("недоступна", (await session.Ask("/write test.txt text", Deny, default)).Text);
        session.SetEnabled("plugin", "anya.code", true);
        string file = Path.Combine(session.Workspace, "test.txt");
        await session.Ask("/write test.txt text", Deny, default);
        Assert.False(File.Exists(file));
        await session.Ask("/write test.txt text", Allow, default);
        Assert.Equal("text", await File.ReadAllTextAsync(file));
        session.SetEnabled("tool", ToolNames.WriteFile, false);
        Assert.Null(session.UndoPath);
        await session.Ask("/undo", Allow, default);
        Assert.True(File.Exists(file));
        session.SetEnabled("tool", ToolNames.WriteFile, true);
        Assert.Equal("test.txt", session.UndoPath);
        await session.Ask("/undo", Allow, default);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void UnknownToolsAndFailedWritesDoNotChangeRuntime()
    {
        using var session = Open();
        var path = Path.Combine(_temp.FullName, "tools.json");
        Assert.Throws<InvalidOperationException>(() => session.SetEnabled("tool", "missing.tool", false));
        Assert.False(File.Exists(path));
        Directory.CreateDirectory(path);
        var failure = Record.Exception(() => session.SetEnabled("plugin", "anya.system", false));
        Assert.True(failure is IOException or UnauthorizedAccessException);
        Assert.Contains(ToolNames.GetDateTime, session.Tools);
        Assert.Empty(_temp.GetFiles("*.tmp"));
    }

    [Fact]
    public async Task ManualReadRequiresConfirmationForLaterChatSearchAndManualFetch()
    {
        using var session = Open();
        await File.WriteAllTextAsync(Path.Combine(session.Workspace, "local.txt"), "local data");
        var prompts = new List<string>();
        Task<bool> Reject(string prompt)
        {
            prompts.Add(prompt);
            return Task.FromResult(false);
        }

        var read = await session.RunToolAsync(ToolNames.ReadFile,
            """{"path":"local.txt"}""", Reject, default);
        Assert.Equal("Executed", read.Status);
        Assert.Empty(prompts);

        var search = await session.Ask("/search query test", Reject, default);
        Assert.Equal("Denied", Assert.Single(search.ToolCalls!).Status);
        Assert.Contains("локальные файлы", Assert.Single(prompts));

        var fetch = await session.RunToolAsync(ToolNames.WebFetch,
            """{"url":"https://example.com/"}""", Reject, default);
        Assert.Equal("Denied", fetch.Status);
        Assert.Equal(2, prompts.Count);
        Assert.Contains("локальные файлы", prompts[1]);
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);
    private static Task<bool> Allow(string _) => Task.FromResult(true);
}
