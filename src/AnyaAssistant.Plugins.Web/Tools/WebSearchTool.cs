using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class WebSearchTool : WebToolBase, IConfirmationDescriber
{
    private readonly IWebSearchProvider _provider;

    public WebSearchTool(IWebSearchProvider provider)
        : base(
            AnyaAssistant.Abstractions.Tools.ToolNames.WebSearch,
            "Search the web through the configured search provider.",
            RiskLevel.Moderate,
            """{"type":"object","properties":{"query":{"type":"string","maxLength":500},"maxResults":{"type":"integer","minimum":1,"maximum":10}},"required":["query"],"additionalProperties":false}""")
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    }

    public string DescribeAction(string arguments)
    {
        var (query, maxResults) = ParseSearchArguments(arguments);
        var target = _provider is ISearchRequestDescriber describer
            ? describer.DescribeRequestUri(query, maxResults).AbsoluteUri
            : $"провайдер {_provider.GetType().Name}";

        return $"Выполнить поиск в интернете?\nЗапрос: «{query}»\nАдрес запроса: {target}";
    }

    public override async Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default)
    {
        var (query, maxResults) = ParseSearchArguments(arguments);

        IReadOnlyList<WebSearchResult> results;
        try
        {
            results = await _provider.SearchAsync(query, maxResults, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ArgumentException)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Не пробрасываем наружу сырые ошибки XML/JSON/HTTP и текст ответа провайдера:
            // пользователь получает понятное сообщение на русском, причина остаётся во InnerException.
            throw new InvalidOperationException(
                "Не удалось выполнить поиск в интернете. Проверьте подключение и настройки выбранного провайдера (например, SearXNG через команду search в CLI или /search в чате).",
                exception);
        }

        return ToJson(results.Take(maxResults).ToArray());
    }

    private (string Query, int MaxResults) ParseSearchArguments(string arguments)
    {
        using var document = ParseArguments(arguments);
        var query = NormalizeQuery(GetRequiredString(document.RootElement, "query", 500));
        var maxResults = GetInt32(document.RootElement, "maxResults", 5, 1, 10);
        return (query, maxResults);
    }

    private static string NormalizeQuery(string query)
    {
        // Схлопываем пробелы и переводы строк: запрос уходит в URL и показывается в подтверждении.
        var normalized = string.Join(
            ' ',
            query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (normalized.Length is 0 or > 500)
            throw new ArgumentException("Поисковый запрос должен содержать от 1 до 500 символов.");

        if (normalized.Any(char.IsControl))
            throw new ArgumentException("Поисковый запрос содержит недопустимые символы.");

        return normalized;
    }
}
