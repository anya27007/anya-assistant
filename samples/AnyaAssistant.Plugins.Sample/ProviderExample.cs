// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Plugins.Web.Tools;

namespace AnyaAssistant.Plugins.Sample;

// Offline example for testing discovery without API keys or network requests.
public sealed class ProviderExample : IBrainPlugin, ISearchPlugin, IBrain
{
    public string Model => "offline-demo";
    public IReadOnlyCollection<ITool> CreateTools() => [];
    public IBrain CreateBrain() => this;

    public Task<BrainResponse> ProcessAsync(BrainRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new BrainResponse { Text = Model });
    }

    public Uri DescribeRequestUri(string query, int maxResults) =>
        new($"https://example.org/?q={Uri.EscapeDataString(query)}");

    public Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query, int maxResults, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<WebSearchResult>>(
            [new("Demo", DescribeRequestUri(query, maxResults).AbsoluteUri, query)]);
    }
}
