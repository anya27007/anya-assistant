using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class WebSearchTool : WebToolBase
{
    private readonly IWebSearchProvider _provider;

    public WebSearchTool(IWebSearchProvider provider)
        : base(
            AnyaAssistant.Abstractions.Tools.ToolNames.WebSearch,
            "Search the web through the configured SearXNG-compatible provider.",
            RiskLevel.Moderate,
            """{"type":"object","properties":{"query":{"type":"string","maxLength":500},"maxResults":{"type":"integer","minimum":1,"maximum":10}},"required":["query"],"additionalProperties":false}""")
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    }

    public override async Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var query = GetRequiredString(document.RootElement, "query", 500);
        var maxResults = GetInt32(document.RootElement, "maxResults", 5, 1, 10);

        var results = await _provider.SearchAsync(query, maxResults, cancellationToken);
        return ToJson(results);
    }
}
