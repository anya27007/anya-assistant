// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class ConfigChatCommandTests
{
    [Fact]
    public async Task ShowDisplaysCloudAndSearchSettingsWithoutSecret()
    {
        var cloud = new FakeCloud
        {
            Settings = new CloudSettings("openrouter", "https://openrouter.ai/api/v1/chat/completions", "model-a", true)
        };
        var search = new FakeSearch();
        var host = new FakeHost();
        var command = Create(cloud, search);

        await command.ExecuteAsync(Context(host), CancellationToken.None);

        string text = host.LastMessage;
        Assert.Contains("Brain:Cloud:Provider = openrouter", text);
        Assert.Contains("Brain:Cloud:Model = model-a", text);
        Assert.Contains("Brain:Cloud:Endpoint = https://openrouter.ai/api/v1/chat/completions", text);
        Assert.Contains("Brain:Cloud:ApiKey = [установлен]", text);
        Assert.Contains("WebSearch:Provider = bing", text);
    }

    [Fact]
    public async Task CloudShortcutSavesProviderModelAndEndpoint()
    {
        var cloud = new FakeCloud();
        var host = new FakeHost();
        var command = Create(cloud, new FakeSearch());

        await command.ExecuteAsync(
            Context(host, "cloud", "custom", "my-model", "https://my.example/v1"),
            CancellationToken.None);

        Assert.Equal("custom", cloud.SavedProvider);
        Assert.Equal("my-model", cloud.SavedModel);
        Assert.NotNull(cloud.SavedEndpoint);
        Assert.Contains("https://my.example/v1", host.LastMessage);
    }

    [Fact]
    public async Task SetModelAndEndpointPreserveOtherCloudFields()
    {
        var cloud = new FakeCloud
        {
            Settings = new CloudSettings("openrouter", "https://openrouter.ai/api/v1/chat/completions", "old-model", false)
        };
        var host = new FakeHost();
        var command = Create(cloud, new FakeSearch());

        await command.ExecuteAsync(Context(host, "set", "Brain:Cloud:Model", "new-model"), CancellationToken.None);
        Assert.Equal("openrouter", cloud.SavedProvider);
        Assert.Equal("new-model", cloud.SavedModel);
        Assert.Equal("https://openrouter.ai/api/v1/chat/completions", cloud.SavedEndpoint);

        await command.ExecuteAsync(
            Context(host, "set", "Brain:Cloud:Endpoint", "https://other.example/v1"),
            CancellationToken.None);
        Assert.Equal("new-model", cloud.SavedModel);
        Assert.Equal("https://other.example/v1", cloud.SavedEndpoint);
    }

    [Fact]
    public async Task ApiKeyStoredThroughChatAndIsNotEchoed()
    {
        var cloud = new FakeCloud();
        var host = new FakeHost();
        var command = Create(cloud, new FakeSearch());

        await command.ExecuteAsync(
            Context(host, "set-key", "sk-secret-123"),
            CancellationToken.None);

        Assert.Equal("sk-secret-123", cloud.SavedKey);
        Assert.Contains("Ключ API сохранён", host.LastMessage);
        Assert.DoesNotContain("sk-secret-123", host.LastMessage);

        await command.ExecuteAsync(
            Context(host, "set", "Brain:Cloud:ApiKey", "sk-secret-456"),
            CancellationToken.None);
        Assert.Equal("sk-secret-456", cloud.SavedKey);
        Assert.DoesNotContain("sk-secret-456", host.LastMessage);
    }

    [Fact]
    public async Task SetKeyRequiresValue()
    {
        var host = new FakeHost();
        var command = Create(new FakeCloud(), new FakeSearch());

        await command.ExecuteAsync(Context(host, "set-key"), CancellationToken.None);

        Assert.Contains("Использование", host.LastMessage);
    }

    [Fact]
    public async Task SetSearchProviderAndEndpointUsesSearchRuntime()
    {
        var search = new FakeSearch();
        var host = new FakeHost();
        var command = Create(new FakeCloud(), search);

        await command.ExecuteAsync(
            Context(host, "search", "searxng", "https://searx.example/"),
            CancellationToken.None);
        Assert.Equal("searxng", search.SavedProvider);
        Assert.Equal("https://searx.example/", search.LastEndpoint);

        await command.ExecuteAsync(
            Context(host, "set", "WebSearch:Endpoint", "https://searx2.example/"),
            CancellationToken.None);
        Assert.Equal("https://searx2.example/", search.LastEndpoint);
    }

    [Fact]
    public async Task UnknownKeyReturnsUsageHint()
    {
        var host = new FakeHost();
        var command = Create(new FakeCloud(), new FakeSearch());

        await command.ExecuteAsync(Context(host, "set", "Unknown:Key", "x"), CancellationToken.None);

        Assert.Contains("не поддерживается", host.LastMessage);
    }

    private static ConfigChatCommand Create(FakeCloud cloud, FakeSearch search)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();
        var settings = new CliSettings(true, false, true, Path.GetTempPath(), LogLevel.Information);
        return new ConfigChatCommand(configuration, settings, new ChatSettingsService(cloud, search));
    }

    private static ChatCommandContext Context(FakeHost host, params string[] arguments) =>
        new(host, [], string.Join(' ', arguments));

    private sealed class FakeHost : IChatCommandHost
    {
        public string LastMessage { get; private set; } = string.Empty;
        public void ClearHistory() { }
        public void Close() { }
        public void WriteSystemMessage(string text) => LastMessage = text;
    }

    private sealed class FakeCloud : ICloudRuntime
    {
        public CloudSettings Settings { get; set; } = new("openai", CloudProfiles.OpenAiEndpoint, "gpt", false);
        public string? SavedProvider { get; private set; }
        public string? SavedEndpoint { get; private set; }
        public string? SavedModel { get; private set; }
        public string? SavedKey { get; private set; }

        public CloudSettings Load() => Settings;

        public CloudSettings Save(string provider, string? endpoint, string model)
        {
            SavedProvider = provider;
            SavedEndpoint = endpoint ?? CloudProfiles.DefaultEndpoint(provider);
            SavedModel = model;
            Settings = new CloudSettings(provider, SavedEndpoint, model, Settings.HasKey);
            return Settings;
        }

        public void SaveKey(string provider, string? endpoint, string apiKey)
        {
            SavedKey = apiKey;
            Settings = Settings with { HasKey = true };
        }

        public void ClearKey(string provider, string? endpoint) =>
            Settings = Settings with { HasKey = false };

        public IBrain CreateBrain() => new EmptyBrain();
    }

    private sealed class EmptyBrain : IBrain
    {
        public Task<BrainResponse> ProcessAsync(BrainRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BrainResponse());
    }

    private sealed class FakeSearch : ISearchRuntime
    {
        public SearchSettings Settings { get; set; } = new(SearchProviders.Bing, "", false);
        public string? SavedProvider { get; private set; }
        public string? LastEndpoint { get; private set; }
        public IReadOnlyList<string> AvailableProviders => SearchProviders.All;

        public SearchSettings Load() => Settings;

        public SearchSettings Save(string provider, string? endpoint, bool? allowInsecureHttp = null)
        {
            string normalized = SearchProviders.NormalizeProvider(provider);
            string resolved = normalized == SearchProviders.SearXng
                ? SearchProviders.NormalizeEndpoint(endpoint, allowInsecureHttp ?? Settings.AllowInsecureHttp)
                : string.Empty;
            SavedProvider = normalized;
            LastEndpoint = resolved;
            Settings = new SearchSettings(normalized, resolved, allowInsecureHttp ?? Settings.AllowInsecureHttp);
            return Settings;
        }
    }
}
