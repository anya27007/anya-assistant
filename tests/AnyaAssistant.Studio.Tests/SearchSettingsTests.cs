// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Runtime;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class SearchSettingsTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public SearchSettingsTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    [Fact]
    public async Task SlashSearchChangesProviderAndSurvivesRestart()
    {
        using (var first = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            var reply = await first.Ask("/search use searxng https://searx.example", Deny, default);
            Assert.Contains("searxng", reply.Text);
            Assert.Equal("searxng", first.SearchInfo?.Provider);
            Assert.Equal("https://searx.example/", first.SearchInfo?.Endpoint);
            Assert.Contains("google", (await first.Ask("/search", Deny, default)).Text);
        }

        using var next = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        Assert.Equal("searxng", next.SearchInfo?.Provider);
        var back = await next.Ask("/search use bing", Deny, default);
        Assert.Contains("bing", back.Text);
        Assert.Equal(string.Empty, next.SearchInfo?.Endpoint);
    }

    [Fact]
    public async Task BridgeSearchMessageUpdatesStateAndRejectsUnknownFields()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        var messages = new List<string>();
        using var bridge = new AnyaAssistant.UiBridge.ChatBridge(session, messages.Add, "test");

        await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"state"}""");
        using (var state = JsonDocument.Parse(messages.Single()))
            Assert.Equal("duckduckgo", state.RootElement.GetProperty("data").GetProperty("search").GetProperty("provider").GetString());

        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"search","provider":"searxng","endpoint":"https://searx.example"}""");
        using (var reply = JsonDocument.Parse(messages[^1]))
        {
            Assert.Equal("reply", reply.RootElement.GetProperty("type").GetString());
            Assert.Equal("searxng", reply.RootElement.GetProperty("data").GetProperty("search").GetProperty("provider").GetString());
        }

        int count = messages.Count;
        await bridge.ReceiveAsync("""{"channel":"test","id":3,"type":"search","provider":"bing","endpoint":"","extra":"x"}""");
        Assert.Equal(count, messages.Count);
    }

    [Fact]
    public async Task SearchChangesOverrideFileDefaultsButRespectEnvironmentAndInvalidInput()
    {
        var config = Path.Combine(_temp.FullName, "appsettings.json");
        await File.WriteAllTextAsync(config, """{"WebSearch":{"Provider":"google","AllowInsecureHttp":true}}""");
        Environment.SetEnvironmentVariable("ANYA_CONFIG", config);
        using (var first = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            Assert.Equal("google", first.SearchInfo?.Provider);
            var messages = new List<string>();
            using var bridge = new AnyaAssistant.UiBridge.ChatBridge(first, messages.Add, "test");
            await bridge.ReceiveAsync("""{"channel":"test","id":1,"type":"search","provider":"custom","endpoint":"https://example.test/Case/Sensitive","allowInsecureHttp":false}""");
            Assert.Equal("https://example.test/Case/Sensitive", first.SearchInfo?.Endpoint);
            Assert.False(first.SearchInfo?.AllowInsecureHttp);
            await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"search","provider":"searxng","endpoint":"http://example.test","allowInsecureHttp":false}""");
            using var error = JsonDocument.Parse(messages[^1]);
            Assert.Equal("error", error.RootElement.GetProperty("type").GetString());
            Assert.Equal("custom", first.SearchInfo?.Provider);
        }
        using (var next = new StudioSession(_temp.FullName, catalog: new EmptyCatalog()))
        {
            Assert.Equal("custom", next.SearchInfo?.Provider);
            Assert.False(next.SearchInfo?.AllowInsecureHttp);
        }
        Environment.SetEnvironmentVariable("ANYA_WebSearch__Provider", "bing");
        using var fixedSession = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        Assert.True(fixedSession.ToolSettings.ProviderLocked);
        Assert.Equal("bing", fixedSession.SearchInfo?.Provider);
        Assert.Throws<InvalidOperationException>(() => fixedSession.ConfigureSearch("google", null, false));
    }

    [Fact]
    public async Task DisabledPluginsLeaveChatAvailableWithoutTools()
    {
        const string key = "ANYA_Plugins__Enabled";
        string? previous = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, "false");
            using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
            Assert.Empty(session.Tools);
            Assert.Null(session.SearchInfo);
            Assert.Contains("CommandOnly", (await session.Ask("/mode", Deny, default)).Text);
            Assert.Contains("недоступна", (await session.Ask("/write test.txt text", Deny, default)).Text);
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, previous);
        }
    }

    [Fact]
    public void RuntimeDiscoversPluginsWithoutReferencingTheirAssemblies()
    {
        Assert.DoesNotContain(typeof(StudioSession).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("AnyaAssistant.Plugins.", StringComparison.Ordinal));
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog());
        Assert.Contains("code.write_file", session.Tools);
        Assert.Contains("system.run_command", session.Tools);
        Assert.Contains("web.search", session.Tools);
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);

    private sealed class EmptyCatalog : IApplicationCatalog
    {
        public IReadOnlyList<InstalledApplication> Find(string query, int maxResults = 5) => [];
    }
}
