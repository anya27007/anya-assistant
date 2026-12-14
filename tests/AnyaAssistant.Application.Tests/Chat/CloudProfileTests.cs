// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using Xunit;

namespace AnyaAssistant.Application.Tests.Chat;

public sealed class CloudProfileTests
{
    [Theory]
    [InlineData("openai", null, "openai")]
    [InlineData("OpenRouter", null, "openrouter")]
    [InlineData("", "https://openrouter.ai/api/v1/chat/completions", "openrouter")]
    [InlineData(null, "https://example.org/v1/chat/completions", "openai")]
    [InlineData("custom", null, "custom")]
    public void NormalizesProvider(string? provider, string? endpoint, string expected)
        => Assert.Equal(expected, CloudProfiles.NormalizeProvider(provider, endpoint));

    [Fact]
    public void RejectsUnknownProvider()
        => Assert.Throws<InvalidOperationException>(() => CloudProfiles.NormalizeProvider("anthropic"));

    [Theory]
    [InlineData("openai", "https://api.openai.com/v1/chat/completions")]
    [InlineData("openrouter", "https://openrouter.ai/api/v1/chat/completions")]
    public void UsesPresetEndpoints(string provider, string expected)
        => Assert.Equal(expected, CloudProfiles.ResolveEndpoint(provider, null).AbsoluteUri);

    [Theory]
    [InlineData("https://openrouter.ai/api/v1", "https://openrouter.ai/api/v1/chat/completions")]
    [InlineData("https://openrouter.ai/api/v1/", "https://openrouter.ai/api/v1/chat/completions")]
    [InlineData("https://example.org/custom/chat", "https://example.org/custom/chat")]
    public void ResolvesPartialAndCustomEndpoints(string configured, string expected)
        => Assert.Equal(expected, CloudProfiles.ResolveEndpoint("custom", configured).AbsoluteUri);

    [Theory]
    [InlineData("custom", null)]
    [InlineData("custom", "http://example.org/v1/chat/completions")]
    [InlineData("custom", "not a uri")]
    [InlineData("custom", "https://user:pass@example.org/v1/chat/completions")]
    public void RejectsUnsafeEndpoints(string provider, string? configured)
        => Assert.Throws<InvalidOperationException>(() => CloudProfiles.ResolveEndpoint(provider, configured));

    [Fact]
    public void SecretTargetUsesEndpointAuthority()
    {
        Assert.Equal("AnyaAssistant/api.openai.com",
            CloudProfiles.SecretTarget(new Uri("https://api.openai.com/v1/chat/completions")));
        Assert.Equal("AnyaAssistant/openrouter.ai",
            CloudProfiles.SecretTarget(new Uri(CloudProfiles.OpenRouterEndpoint)));
        Assert.Equal("AnyaAssistant/example.org:8443",
            CloudProfiles.SecretTarget(new Uri("https://example.org:8443/v1/chat/completions")));
    }
}
