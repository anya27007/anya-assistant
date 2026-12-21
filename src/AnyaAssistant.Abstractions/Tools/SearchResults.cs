using System.Text.Json;
using AnyaAssistant.Plugins.Web.Tools;

namespace AnyaAssistant.Abstractions.Tools;

public static class SearchResults
{
    public static string Format(string content)
    {
        try
        {
            var results = JsonSerializer.Deserialize<WebSearchResult[]>(content, JsonSerializerOptions.Web);
            var lines = new List<string>();
            foreach (var item in results ?? [])
            {
                if (item == null || !Uri.TryCreate(item.Url, UriKind.Absolute, out var url)
                    || url.Scheme is not ("https" or "http") || url.UserInfo.Length != 0)
                    continue;

                var title = string.IsNullOrWhiteSpace(item.Title) ? url.Host : item.Title.Trim();
                var snippet = string.IsNullOrWhiteSpace(item.Snippet) ? "" : $"\n{item.Snippet.Trim()}";
                lines.Add($"**{title}**{snippet}\n{url.AbsoluteUri}");
            }
            return lines.Count == 0 ? "Поиск не дал результатов." : string.Join("\n\n", lines);
        }
        catch (JsonException)
        {
            return "Провайдер вернул некорректные результаты поиска.";
        }
    }
}
