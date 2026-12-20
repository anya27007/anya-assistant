namespace AnyaAssistant.Plugins.Web.Tools;

public interface IWebSearchProvider
{
    Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Необязательный интерфейс провайдера: позволяет показать пользователю точный URL,
/// на который уйдёт поисковый запрос. Не должен выполнять сетевых вызовов.
/// </summary>
public interface ISearchRequestDescriber
{
    Uri DescribeRequestUri(string query, int maxResults);
}

public sealed record WebSearchResult(
    string Title,
    string Url,
    string Snippet);
