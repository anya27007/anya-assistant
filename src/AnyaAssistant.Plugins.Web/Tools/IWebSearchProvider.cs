namespace AnyaAssistant.Plugins.Web.Tools;

public interface IWebSearchProvider
{
    Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default);
}

public sealed record WebSearchResult(
    string Title,
    string Url,
    string Snippet);
