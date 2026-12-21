using System.Diagnostics;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Web.Tools;

public sealed class FindSiteTool : WebToolBase, IConfirmationDescriber
{
    private readonly IWebSearchProvider _provider;
    private readonly Func<string> _source;

    public FindSiteTool(IWebSearchProvider provider, string source)
        : this(provider, () => source)
    {
    }

    public FindSiteTool(IWebSearchProvider provider, Func<string> source)
        : base(ToolNames.FindSite, "Find the first public HTTPS site by name.", RiskLevel.Dangerous,
            """{"type":"object","properties":{"query":{"type":"string","maxLength":128}},"required":["query"],"additionalProperties":false}""")
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    internal Func<string, CancellationToken, Task> CheckHost { get; init; } = WebFetchTool.EnsurePublicHostAsync;

    private string Query(string arguments)
    {
        using var doc = ParseArguments(arguments);
        var query = GetRequiredString(doc.RootElement, "query", 128).Trim();
        if (query.Any(char.IsControl) || query.IndexOfAny(['/', '\\', ':', '@', '?', '#']) >= 0)
            throw new ArgumentException("Укажите только название сайта.");
        return query;
    }

    public string DescribeAction(string arguments) => $"Найти сайт через {_source()}?\nЗапрос «{Query(arguments)}»";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        var results = await _provider.SearchAsync(Query(arguments), 8, cancellationToken);
        foreach (var result in results)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!OpenSiteTool.TryAddress(result.Url, out var address)) continue;
            try { await CheckHost(address.IdnHost, cancellationToken); }
            catch (Exception ex) when (ex is ArgumentException or HttpRequestException) { continue; }
            return address.AbsoluteUri;
        }
        throw new InvalidOperationException("Не найден публичный HTTPS-сайт. Укажите домен.");
    }
}

public sealed class OpenSiteTool(Action<string> open)
    : WebToolBase(ToolNames.OpenSite, "Open a confirmed HTTPS domain in the default browser.", RiskLevel.Dangerous,
        """{"type":"object","properties":{"url":{"type":"string","maxLength":2048}},"required":["url"],"additionalProperties":false}"""),
        IPreparedConfirmation
{
    public OpenSiteTool() : this(url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }

    internal static bool TryAddress(string input, out Uri address)
    {
        address = null!;
        if (input.Length > 2048 || input.Any(char.IsControl) || input.Contains('\\') ||
            !Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Port != 443 || uri.UserInfo.Length != 0 || uri.IsLoopback ||
            uri.HostNameType != UriHostNameType.Dns)
            return false;
        address = new UriBuilder(uri) { Host = uri.IdnHost }.Uri;
        var host = address.IdnHost;
        return address.AbsoluteUri.Length <= 2048 && address.HostNameType == UriHostNameType.Dns
            && host.Contains('.') && !host.EndsWith('.') && !host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase)
            && host.Split('.')[^1] is not ("local" or "internal" or "localhost");
    }

    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        using var doc = ParseArguments(arguments);
        if (!TryAddress(GetRequiredString(doc.RootElement, "url", 2048), out var uri))
            throw new ArgumentException("Разрешены только публичные HTTPS-сайты.");
        var url = uri.AbsoluteUri;
        // Браузер разрешает домен с собственными настройками DNS и прокси.
        return new($"Открыть сайт в браузере?\n{url}", token =>
        {
            token.ThrowIfCancellationRequested();
            open(url);
            return Task.FromResult(url);
        });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default) =>
        PrepareAction(arguments).ExecuteAsync(cancellationToken);
}
