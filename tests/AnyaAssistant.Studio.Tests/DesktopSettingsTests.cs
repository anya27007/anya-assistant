// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge;
using AnyaAssistant.UiBridge.Messages;
using AnyaAssistant.UiBridge.Validation;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class DesktopSettingsTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public DesktopSettingsTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    [Fact]
    public void AskAcceptsOnlyBooleanOptionsAndDefaultsToManualAndLimited()
    {
        const string prefix = """{"channel":"test","type":"ask","id":1,"text":"тест" """;
        Assert.True(MessageValidator.TryParse(prefix + "}", "test", out var legacy));
        Assert.Equal(new AskMessage(1, "тест", false, false), legacy);
        Assert.True(MessageValidator.TryParse(prefix + ""","autoOpen":true,"unlimitedIterations":true}""", "test", out var both));
        Assert.Equal(new AskMessage(1, "тест", true, true), both);
        Assert.False(MessageValidator.TryParse(prefix + ""","unlimitedIterations":1}""", "test", out _));
        Assert.False(MessageValidator.TryParse(prefix + ""","autoOpen":true,"extra":true}""", "test", out _));
    }

    [Fact]
    public void StartupLoadsSettingsAndRecoversFromCorruptFile()
    {
        var state = DesktopPreferences.Load(_temp.FullName);
        Assert.True(state.Settings.CloseToTray);
        Assert.False(state.Settings.StartHidden);
        Assert.Null(state.Warning);
        Assert.Equal(2, state.Settings.GlobalShortcuts.Count());

        var shortcuts = new Dictionary<string, string>(state.Defaults)
        {
            ["toggleWindow"] = "",
            ["activateVoice"] = "Ctrl+Shift+F8",
            ["newChat"] = "Alt+N",
            ["send"] = "Ctrl+Enter",
            ["lineBreak"] = "Enter"
        };
        new DesktopPreferences(false, true, shortcuts).Save(_temp.FullName);
        var restored = DesktopPreferences.Load(_temp.FullName);
        Assert.Null(restored.Warning);
        Assert.False(restored.Settings.CloseToTray);
        Assert.True(restored.Settings.StartHidden);
        Assert.Equal(shortcuts, restored.Settings.Shortcuts);
        Assert.Equal("Ctrl+Shift+F8", Assert.Single(restored.Settings.GlobalShortcuts).Value);

        var path = Path.Combine(_temp.FullName, "desktop.json");
        File.WriteAllText(path, "{");
        var fallback = DesktopPreferences.Load(_temp.FullName);
        Assert.NotNull(fallback.Warning);
        Assert.Equal(DesktopPreferences.Default, fallback.Settings);
        Assert.Equal("{", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("toggleWindow", "A")]
    [InlineData("activateVoice", "Shift+Space")]
    [InlineData("activateVoice", "Ctrl+F12")]
    [InlineData("search", "Ctrl+N")]
    [InlineData("send", "Ctrl+Alt+A")]
    [InlineData("chat", "Alt+F4")]
    [InlineData("history", "Ctrl+Ctrl+X")]
    [InlineData("history", "Ctrl+F25")]
    [InlineData("history", "Ctrl+F01")]
    [InlineData("history", "Ctrl+F1\0")]
    [InlineData("chat", "Shift+Y")]
    [InlineData("other", "Alt+X")]
    public void InvalidShortcutsAreNotPersisted(string action, string binding)
    {
        var shortcuts = new Dictionary<string, string>(DesktopPreferences.Defaults) { [action] = binding };
        var settings = new DesktopPreferences(false, true, shortcuts);
        Assert.Throws<ArgumentException>(() => settings.Save(_temp.FullName));
        Assert.Empty(_temp.EnumerateFiles());
    }

    [Theory]
    [InlineData("Ctrl+Alt+A", 3u, 65u)]
    [InlineData("Ctrl+Alt+Space", 3u, 32u)]
    [InlineData("Ctrl+Shift+F8", 6u, 119u)]
    [InlineData("Alt+9", 1u, 57u)]
    [InlineData("Shift+Enter", 4u, 13u)]
    public void MapsWebKeysToWindowsCodes(string binding, uint modifiers, uint key)
        => Assert.Equal(new Shortcut(modifiers, key), Shortcut.Parse(binding));

    [Fact]
    public async Task BridgeValidatesBeforeCallingDesktopAndReportsConflicts()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        var requests = new List<DesktopRequest>();
        var responses = new List<string>();
        using var bridge = new ChatBridge(session, responses.Add, "test", desktop: request =>
        {
            requests.Add(request);
            return new DesktopState(request.Settings ?? DesktopPreferences.Default);
        });

        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"desktop"}""");
        using (var state = JsonDocument.Parse(Assert.Single(responses)))
            Assert.Equal("Ctrl+Alt+A", state.RootElement.GetProperty("data").GetProperty("defaults").GetProperty("toggleWindow").GetString());
        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"desktopHide"}""");
        Assert.True(requests[^1].Hide);

        var shortcuts = new Dictionary<string, string>(DesktopPreferences.Defaults) { ["chat"] = "Ctrl+Shift+1" };
        string Save() => JsonSerializer.Serialize(new
        {
            channel = "test", id = 3, type = "desktopSave", closeToTray = false, startHidden = true, shortcuts
        });
        await bridge.ReceiveAsync(Save());
        Assert.Equal("Ctrl+Shift+1", requests[^1].Settings!.Shortcuts["chat"]);
        Assert.False(requests[^1].Settings!.CloseToTray);
        Assert.True(requests[^1].Settings!.StartHidden);
        shortcuts["chat"] = shortcuts["voice"];
        await bridge.ReceiveAsync(Save());
        using var error = JsonDocument.Parse(responses[^1]);
        Assert.Equal("error", error.RootElement.GetProperty("type").GetString());
        Assert.Equal(3, requests.Count);

        shortcuts["unknown"] = "";
        Assert.False(MessageValidator.TryParse(Save(), "test", out _));
        shortcuts.Remove("unknown");
        shortcuts.Remove("chat");
        Assert.False(MessageValidator.TryParse(Save(), "test", out _));
        Assert.False(MessageValidator.TryParse("""{"channel":"other","id":4,"type":"desktopHide"}""", "test", out _));
        Assert.False(MessageValidator.TryParse("""{"channel":"test","id":5,"type":"desktop","extra":0}""", "test", out _));
    }
}
