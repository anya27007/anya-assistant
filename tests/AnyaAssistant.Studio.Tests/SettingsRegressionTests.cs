// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class SettingsRegressionTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public SettingsRegressionTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    private StudioSession Open() =>
        new(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());

    [Fact]
    public async Task SettingsSavedThroughBridgeSurviveRestart()
    {
        var workspace = Path.Combine(_temp.FullName, "work");
        var plugins = Path.Combine(_temp.FullName, "plugins");
        Directory.CreateDirectory(workspace);
        Directory.CreateDirectory(plugins);

        using (var first = Open())
        {
            var messages = new List<string>();
            using var bridge = new ChatBridge(first, messages.Add, "test");
            await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"profile","name":"  Слава  ","preferences":"Кратко"}""");
            await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"modelSave","mode":"CommandOnly","localModel":"llama-saved","localEndpoint":"http://127.0.0.1:11434","fallback":"","title":"Аня Тест","referer":"https://example.org/"}""");
            await bridge.ReceiveAsync("""{"channel":"test","id":3,"type":"behavior","saveHistory":true,"handsFree":true,"autoSpeak":false,"captions":true}""");
            Assert.All(messages, message =>
            {
                using var reply = JsonDocument.Parse(message);
                Assert.Equal("reply", reply.RootElement.GetProperty("type").GetString());
            });
            Assert.Equal("Слава", first.User.Name);
            first.SaveStorage(new StorageOptions(workspace, plugins, true, "trusted.plugin"));

            await first.Ask("запомни меня", Deny, default);
        }

        using (var next = Open())
        {
            Assert.Equal(new Profile("Слава", "Кратко", StudioSession.DefaultChat), next.User);
            var preferences = JsonSerializer.SerializeToElement(next.Preferences);
            var models = preferences.GetProperty("models");
            Assert.Equal("llama-saved", models.GetProperty("LocalModel").GetString());
            Assert.Equal("http://127.0.0.1:11434/", models.GetProperty("LocalEndpoint").GetString());
            Assert.Equal("Аня Тест", models.GetProperty("Title").GetString());
            Assert.Equal("https://example.org/", models.GetProperty("Referer").GetString());
            var storage = preferences.GetProperty("storage");
            Assert.Equal(Path.GetFullPath(workspace), storage.GetProperty("Workspace").GetString());
            Assert.Equal(Path.GetFullPath(plugins), storage.GetProperty("PluginsDirectory").GetString());
            Assert.Equal("trusted.plugin", storage.GetProperty("Trusted").GetString());
            Assert.False(preferences.GetProperty("restartRequired").GetBoolean());
            var behavior = preferences.GetProperty("behavior");
            Assert.True(behavior.GetProperty("SaveHistory").GetBoolean());
            Assert.True(behavior.GetProperty("HandsFree").GetBoolean());
            Assert.False(behavior.GetProperty("AutoSpeak").GetBoolean());
            Assert.True(behavior.GetProperty("Captions").GetBoolean());
            Assert.Equal(Path.GetFullPath(workspace), next.Workspace);
            Assert.Contains(next.History, turn => turn.Question == "запомни меня");
        }

        using var restarted = Open();
        Assert.Contains(restarted.History, turn => turn.Question == "запомни меня");
    }

    [Fact]
    public void InvalidSettingsDoNotChangePreferences()
    {
        using var session = Open();
        Assert.Throws<ArgumentException>(() => session.SaveModels("Local",
            new ModelOptions("", "http://localhost:11434/", "", "", "")));
        Assert.Throws<ArgumentException>(() => session.SaveModels("CommandOnly",
            new ModelOptions("llama", "ftp://localhost:11434/", "", "", "")));
        Assert.Throws<ArgumentException>(() => session.SaveModels("CommandOnly",
            new ModelOptions("llama", "http://localhost:11434/", "cloud", "", "https://example.org/?q=1")));
        Assert.Throws<ArgumentException>(() => session.SaveStorage(
            new StorageOptions("relative", Path.GetTempPath(), true, "")));
        Assert.Throws<DirectoryNotFoundException>(() => session.SaveStorage(
            new StorageOptions(_temp.FullName, Path.Combine(_temp.FullName, "missing"), true, "")));
        Assert.False(File.Exists(Path.Combine(_temp.FullName, "preferences.json")));
    }

    [Fact]
    public async Task EnvironmentOverridesAndInvalidBridgeSettingsAreReported()
    {
        Environment.SetEnvironmentVariable("ANYA_Brain__Local__Model", "forced-model");
        using var session = Open();
        var messages = new List<string>();
        using var bridge = new ChatBridge(session, messages.Add, "test");

        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"modelSave","mode":"Local","localModel":"other-model","localEndpoint":"http://localhost:11434/","fallback":"","title":"","referer":""}""");
        using (var reply = JsonDocument.Parse(Assert.Single(messages)))
        {
            Assert.Equal("error", reply.RootElement.GetProperty("type").GetString());
            Assert.Contains("ANYA_Brain__Local__Model", reply.RootElement.GetProperty("data").GetString());
        }
        var preferences = JsonSerializer.SerializeToElement(session.Preferences);
        Assert.Equal("forced-model", preferences.GetProperty("models").GetProperty("LocalModel").GetString());

        messages.Clear();
        var count = messages.Count;
        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"modelSave","mode":"Local","localModel":"other-model","localEndpoint":"http://localhost:11434/","fallback":"","title":"","referer":"","extra":1}""");
        Assert.Equal(count, messages.Count);

        Environment.SetEnvironmentVariable("ANYA_SAVE_HISTORY", "1");
        Assert.Throws<InvalidOperationException>(() =>
            session.SaveBehavior(new BehaviorOptions(true, false, true, true)));
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);
}
