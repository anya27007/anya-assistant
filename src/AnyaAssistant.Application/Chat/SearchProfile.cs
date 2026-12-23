// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Application.Chat;

/// <summary>Выбранный провайдер веб-поиска. Endpoint хранится только для провайдеров, которым он нужен.</summary>
public sealed record SearchSettings(string Provider, string Endpoint, bool AllowInsecureHttp);

/// <summary>Описание поддерживаемых провайдеров поиска и проверка их настроек.</summary>
public static class SearchProviders
{
    public const string Google = "google";
    public const string Bing = "bing";
    public const string SearXng = "searxng";
    public const string Custom = "custom";
    public const string DuckDuckGo = "duckduckgo";
    public const string Default = DuckDuckGo;

    public static IReadOnlyList<string> All { get; } = [DuckDuckGo, Google, Bing, SearXng, Custom];

    public static string NormalizeProvider(string? provider)
    {
        string value = provider?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length == 0) return Default;
        return value switch
        {
            DuckDuckGo or Google or Bing or SearXng or Custom => value,
            _ when value.StartsWith("plugin.", StringComparison.Ordinal) => value,
            _ => throw new InvalidOperationException(
                $"Неизвестный провайдер поиска: {provider}. Доступны: {string.Join(", ", All)}.")
        };
    }

    public static string DisplayName(string provider) => NormalizeProvider(provider) switch
    {
        Google => "Google",
        DuckDuckGo => "DuckDuckGo",
        Bing => "Bing",
        SearXng => "SearXNG",
        Custom => "Свой поисковик",
        _ => provider
    };

    public static bool NeedsEndpoint(string provider) => NormalizeProvider(provider) is SearXng or Custom;

    public static string NormalizeEndpoint(string? endpoint, bool allowInsecureHttp, bool exactPath = false)
    {
        string raw = endpoint?.Trim() ?? string.Empty;
        if (raw.Length == 0)
            throw new InvalidOperationException("Укажите адрес поискового сервиса.");
        if (raw.Length > 500 || raw.Any(char.IsControl))
            throw new ArgumentException("Недопустимый адрес поискового сервиса.");
        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("Укажите полный HTTP- или HTTPS-адрес поискового сервиса.");
        if (!string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("Адрес поискового сервиса не должен содержать учётные данные.");
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("Адрес поискового сервиса не должен содержать параметры или фрагмент.");
        if (uri.Scheme == Uri.UriSchemeHttp && !allowInsecureHttp && !uri.IsLoopback)
            throw new ArgumentException(
                "HTTP разрешён только для localhost. Используйте HTTPS или включите WebSearch:AllowInsecureHttp.");

        if (exactPath) return uri.AbsoluteUri;
        string path = uri.AbsolutePath.EndsWith('/') ? uri.AbsolutePath : uri.AbsolutePath + "/";
        return new UriBuilder(uri) { Path = path }.Uri.ToString();
    }
}

/// <summary>Настройки выбранного провайдера веб-поиска для ChatSession, CLI и Desktop.</summary>
public interface ISearchRuntime
{
    IReadOnlyList<string> AvailableProviders { get; }

    SearchSettings Load();

    SearchSettings Save(string provider, string? endpoint, bool? allowInsecureHttp = null);
}
