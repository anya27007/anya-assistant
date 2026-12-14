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
