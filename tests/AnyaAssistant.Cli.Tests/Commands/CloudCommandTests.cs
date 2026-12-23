// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Hosting;
using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class CloudCommandTests
{
    [Fact]
    public async Task StatusPrintsProviderModelEndpointAndKeyPresence()
    {
        FakeCloud cloud = new()
        {
            Settings = new CloudSettings("openrouter", CloudProfiles.OpenRouterEndpoint, "openai/gpt-4o-mini", true)
        };
        CloudCommand command = new(cloud);
        StringWriter output = new();
        StringWriter error = new();

        int code = await command.ExecuteAsync(Context(output, error), CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("openrouter", output.ToString());
        Assert.Contains(CloudProfiles.OpenRouterEndpoint, output.ToString());
        Assert.Contains("openai/gpt-4o-mini", output.ToString());
        Assert.Contains("сохранён", output.ToString());
        Assert.Equal(string.Empty, error.ToString());
        Assert.NotNull(command.JsonResult);
    }

    [Fact]
    public async Task SetKeyStoresSecretAndDoesNotPrintIt()
    {
        FakeCloud cloud = new();
        CloudCommand command = new(cloud);
        StringWriter output = new();
        StringWriter error = new();

        int code = await command.ExecuteAsync(
            Context(output, error, "set-key", "sk-or-secret"),
            CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal("sk-or-secret", cloud.LastKey);
        Assert.Equal(cloud.Settings.Provider, cloud.KeyProvider);
        Assert.Equal(cloud.Settings.Endpoint, cloud.KeyEndpoint);
        Assert.DoesNotContain("sk-or-secret", output.ToString());
        Assert.DoesNotContain("sk-or-secret", error.ToString());
        Assert.NotNull(command.JsonResult);
    }

    [Fact]
    public async Task ClearKeyCallsRuntime()
    {
        FakeCloud cloud = new();
        CloudCommand command = new(cloud);
        StringWriter output = new();

        int code = await command.ExecuteAsync(Context(output, new StringWriter(), "clear-key"), CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal(1, cloud.ClearCalls);
    }

    [Fact]
    public async Task UseSavesProviderModelAndEndpoint()
    {
        FakeCloud cloud = new();
        CloudCommand command = new(cloud);
        StringWriter output = new();

        int code = await command.ExecuteAsync(
            Context(output, new StringWriter(), "use", "openrouter", "openai/gpt-4o-mini"),
            CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal("openrouter", cloud.LastProvider);
        Assert.Equal("openai/gpt-4o-mini", cloud.LastModel);
        Assert.Null(cloud.LastEndpoint);
        Assert.Contains(CloudProfiles.OpenRouterEndpoint, output.ToString());
    }

    [Theory]
    [InlineData("set-key")]
    [InlineData("use", "openrouter")]
    [InlineData("clear-key", "extra")]
    [InlineData("unknown")]
    public async Task InvalidSyntaxReturnsUsageError(params string[] args)
    {
        FakeCloud cloud = new();
        CloudCommand command = new(cloud);
        StringWriter error = new();

        int code = await command.ExecuteAsync(Context(new StringWriter(), error, args), CancellationToken.None);

        Assert.Equal(2, code);
        Assert.Contains("Использование", error.ToString());
    }

    [Fact]
    public async Task RuntimeErrorIsReportedWithoutStackTrace()
    {
        FakeCloud cloud = new() { Failure = new InvalidOperationException("Некорректный ключ API.") };
        CloudCommand command = new(cloud);
        StringWriter error = new();

        int code = await command.ExecuteAsync(
            Context(new StringWriter(), error, "set-key", "bad"),
            CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("Некорректный ключ API.", error.ToString());
    }

    [Fact]
    public async Task ConfigShowsCloudSettingsAndMasksKeyPresence()
    {
        FakeCloud cloud = new()
        {
            Settings = new CloudSettings("openrouter", CloudProfiles.OpenRouterEndpoint, "openai/gpt-4o-mini", true)
        };
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Brain:Provider"] = "cloud" })
            .Build();
        ConfigCommand command = new(
            configuration,
            new CliSettings(true, false, true, Path.GetTempPath(), Microsoft.Extensions.Logging.LogLevel.Information),
            cloud);
        StringWriter output = new();

        int code = await command.ExecuteAsync(Context(output, new StringWriter()), CancellationToken.None);

        Assert.Equal(0, code);
        string text = output.ToString();
        Assert.Contains("Brain:Cloud:Provider = openrouter", text);
        Assert.Contains("Brain:Cloud:Model = openai/gpt-4o-mini", text);
        Assert.Contains("[сохранён]", text);
        Assert.DoesNotContain("sk-", text);
    }

    private static CliCommandContext Context(TextWriter output, TextWriter error, params string[] args)
        => new(output, error, Services: null!, args);

    private sealed class FakeCloud : ICloudRuntime
    {
        public CloudSettings Settings { get; set; } = new("openai", CloudProfiles.OpenAiEndpoint, "", false);
        public string? LastProvider { get; private set; }
        public string? LastModel { get; private set; }
        public string? LastEndpoint { get; private set; }
        public string? LastKey { get; private set; }
        public string? KeyProvider { get; private set; }
        public string? KeyEndpoint { get; private set; }
        public int ClearCalls { get; private set; }
        public Exception? Failure { get; set; }

        public CloudSettings Load()
        {
            Throw();
            return Settings;
        }

        public CloudSettings Save(string provider, string? endpoint, string model)
        {
            Throw();
            LastProvider = provider;
            LastModel = model;
            LastEndpoint = endpoint;
            string resolved = endpoint ?? CloudProfiles.DefaultEndpoint(provider);
            Settings = new CloudSettings(provider, resolved, model, Settings.HasKey);
            return Settings;
        }

        public void SaveKey(string provider, string? endpoint, string apiKey)
        {
            Throw();
            KeyProvider = provider;
            KeyEndpoint = endpoint;
            LastKey = apiKey;
            Settings = Settings with { HasKey = true };
        }

        public void ClearKey(string provider, string? endpoint)
        {
            Throw();
            ClearCalls++;
            Settings = Settings with { HasKey = false };
        }

        public IBrain CreateBrain()
        {
            Throw();
            return new EmptyBrain();
        }

        private void Throw()
        {
            if (Failure != null) throw Failure;
        }
    }

    private sealed class EmptyBrain : IBrain
    {
        public Task<BrainResponse> ProcessAsync(BrainRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new BrainResponse());
    }
}
