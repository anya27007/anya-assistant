// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Runtime;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class ModeSwitchTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public ModeSwitchTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    [Fact]
    public async Task CommandOnlyMigratesLegacyBindingsIntoCommandsFile()
    {
        var path = Path.Combine(_temp.FullName, "appsettings.json");
        await File.WriteAllTextAsync(path, """
            {
              "Brain": {
                "CommandOnly": {
                  "Commands": {
                    "покажи часы": ["сколько времени"]
                  }
                }
              }
            }
            """);
        Environment.SetEnvironmentVariable("ANYA_CONFIG", path);
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());

        Assert.Contains("Местное время", (await session.Ask("Покажи часы", Deny, default)).Text);
        Assert.Contains("покажи часы", (await session.Ask("/commands", Deny, default)).Text);
        Assert.True(File.Exists(Path.Combine(_temp.FullName, "commands", "commands.json")));
    }

    [Fact]
    public async Task DesktopAndChatCanAddCommandsAndUseThemImmediately()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");
        await bridge.ReceiveAsync("""
            {"channel":"test","id":1,"type":"commandAdd","phrase":"привет","actions":["время"]}
            """);
        using (var added = JsonDocument.Parse(Assert.Single(messages)))
            Assert.Equal("reply", added.RootElement.GetProperty("type").GetString());
        Assert.Contains("Местное время", (await session.Ask("Привет!", Deny, default)).Text);

        Assert.Equal("Команда добавлена.", (await session.Ask("/commands add часы => время + время", Deny, default)).Text);
        Assert.Contains("уже существует", (await session.Ask("/commands add ЧАСЫ! => время", Deny, default)).Text);
        Assert.Contains("распознать", (await session.Ask("/commands add ошибка => неизвестное действие", Deny, default)).Text);
        messages.Clear();
        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"commandList"}""");
        using var listed = JsonDocument.Parse(Assert.Single(messages));
        Assert.Equal(2, listed.RootElement.GetProperty("data").GetProperty("commands").GetArrayLength());

        using var reloaded = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        Assert.Equal(2, (await reloaded.Ask("часы", Deny, default)).Actions.Length);
    }

    [Fact]
    public async Task DesktopEditorUsesPluginSchemaAndCanRenameAndRemoveCommand()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");

        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"commandList"}""");
        using (var listed = JsonDocument.Parse(Assert.Single(messages)))
            Assert.Contains(listed.RootElement.GetProperty("data").GetProperty("tools").EnumerateArray(),
                tool => tool.GetProperty("name").GetString() == "system.open_app" &&
                    tool.GetProperty("parametersJsonSchema").GetString()!.Contains("application", StringComparison.Ordinal));

        messages.Clear();
        await bridge.ReceiveAsync("""
            {"channel":"test","id":2,"type":"commandSave","originalPhrase":"","phrase":"часы","actions":[
                {"toolName":"system.open_app","arguments":"{}","openFoundSite":false}]}
            """);
        using (var invalid = JsonDocument.Parse(Assert.Single(messages)))
            Assert.Equal("error", invalid.RootElement.GetProperty("type").GetString());
        Assert.Empty(session.Commands.List());

        messages.Clear();
        session.Commands.Add("часы", ["время"]);
        var toolName = Assert.Single(Assert.Single(session.Commands.List()).Actions).ToolName;
        await bridge.ReceiveAsync(JsonSerializer.Serialize(new
        {
            channel = "test", id = 3, type = "commandSave", originalPhrase = "часы", phrase = "покажи часы",
            aliases = new[] { "часики", "что на часах" },
            actions = new[] { new { toolName, arguments = "{}", openFoundSite = false } }
        }));
        using (var saved = JsonDocument.Parse(Assert.Single(messages)))
            Assert.Equal("reply", saved.RootElement.GetProperty("type").GetString());
        Assert.Equal("покажи часы", Assert.Single(session.Commands.List()).Phrase);
        Assert.Contains("Местное время", (await session.Ask("Часики!", Deny, default)).Text);
        Assert.Contains("Местное время", (await session.Ask("что на часах", Deny, default)).Text);
        Assert.Throws<ArgumentException>(() => session.Commands.Add("часики", ["время"]));
        Assert.Contains("Местное время", (await session.Ask("покажи часы", Deny, default)).Text);

        messages.Clear();
        await bridge.ReceiveAsync("""{"channel":"test","id":4,"type":"commandRemove","phrase":"покажи часы"}""");
        using (var deleted = JsonDocument.Parse(Assert.Single(messages)))
            Assert.Equal("reply", deleted.RootElement.GetProperty("type").GetString());
        Assert.Empty(session.Commands.List());
    }

    [Fact]
    public async Task MissingPluginStopsChainBeforeFirstAction()
    {
        var folder = _temp.CreateSubdirectory("commands");
        await File.WriteAllTextAsync(Path.Combine(folder.FullName, "commands.json"), """
            {"проверка":["время",{"toolName":"missing.tool","arguments":{}}]}
            """);
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        session.Commands.AddAlias("проверка", "проверь");
        var response = await session.Ask("Проверь", Deny, default);
        Assert.Contains("Инструмент «missing.tool» недоступен", response.Text);
        Assert.Empty(response.Actions);
    }

    [Fact]
    public async Task SlashModeSwitchesBetweenCommandOnlyLocalAndCloud()
    {
        ConfigureTestModes();
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());

        Assert.Equal("CommandOnly", session.Mode);

        Reply local = await session.Ask("/mode local", Deny, default);
        Assert.Contains("Local", local.Text);
        Assert.Equal("Local", session.Mode);
        Assert.Equal("llama-test", session.Model);

        Reply cloud = await session.Ask("/mode cloud", Deny, default);
        Assert.Contains("Cloud", cloud.Text);
        Assert.Equal("Cloud", session.Mode);
        Assert.Equal("gpt-test", session.Model);

        Reply command = await session.Ask("/mode commandonly", Deny, default);
        Assert.Contains("CommandOnly", command.Text);
        Assert.Equal("CommandOnly", session.Mode);
    }

    [Fact]
    public async Task BridgeModeMessageUpdatesStateAndRejectsUnknownFields()
    {
        ConfigureTestModes();
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");

        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"state"}""");
        using (var state = JsonDocument.Parse(messages.Single()))
            Assert.Equal("CommandOnly", state.RootElement.GetProperty("data").GetProperty("mode").GetString());

        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"mode","mode":"Local"}""");
        using (var reply = JsonDocument.Parse(messages[^1]))
        {
            Assert.Equal("reply", reply.RootElement.GetProperty("type").GetString());
            Assert.Equal("Local", reply.RootElement.GetProperty("data").GetProperty("mode").GetString());
            Assert.Equal("llama-test", reply.RootElement.GetProperty("data").GetProperty("model").GetString());
        }

        await bridge.ReceiveAsync("""{"channel":"test","id":3,"type":"mode","mode":"Cloud"}""");
        using (var reply = JsonDocument.Parse(messages[^1]))
        {
            Assert.Equal("Cloud", reply.RootElement.GetProperty("data").GetProperty("mode").GetString());
            Assert.Equal("gpt-test", reply.RootElement.GetProperty("data").GetProperty("model").GetString());
        }

        int count = messages.Count;
        await bridge.ReceiveAsync("""{"channel":"test","id":4,"type":"mode","mode":"Local","extra":1}""");
        await bridge.ReceiveAsync("""{"channel":"test","id":5,"type":"mode"}""");
        Assert.Equal(count, messages.Count);

        await bridge.ReceiveAsync("""{"channel":"test","id":6,"type":"mode","mode":"nope"}""");
        using (var reply = JsonDocument.Parse(messages[^1]))
        {
            Assert.Equal("reply", reply.RootElement.GetProperty("type").GetString());
            Assert.Contains("Неизвестный режим", reply.RootElement.GetProperty("data").GetProperty("text").GetString());
            Assert.Equal("Cloud", reply.RootElement.GetProperty("data").GetProperty("mode").GetString());
        }
    }

    private static void ConfigureTestModes()
    {
        Environment.SetEnvironmentVariable("ANYA_Brain__Local__Model", "llama-test");
        Environment.SetEnvironmentVariable("ANYA_Brain__Cloud__Provider", "openai");
        Environment.SetEnvironmentVariable("ANYA_Brain__Cloud__Model", "gpt-test");
        Environment.SetEnvironmentVariable("ANYA_Brain__Cloud__ApiKey", "sk-test");
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);
}
