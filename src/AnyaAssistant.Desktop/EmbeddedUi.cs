using System.Security.Cryptography;
using System.Text;

namespace AnyaAssistant.Desktop;

internal sealed class EmbeddedUi
{
    private const string Origin = "app://anya/";
    private const string Prefix = "AnyaAssistant.Desktop.WebUI.";
    public string Channel { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public Stream Open(object sender, string scheme, string url, out string contentType)
    {
        contentType = "text/plain";
        if (scheme != "app" || !url.StartsWith(Origin, StringComparison.Ordinal)) return Stream.Null;
        var file = url[Origin.Length..];
        if (file.Contains("..", StringComparison.Ordinal) || file.Contains('\\')) return Stream.Null;
        contentType = Path.GetExtension(file) switch
        {
            ".html" when file == "index.html" => "text/html",
            ".css" => "text/css",
            ".js" => "text/javascript",
            ".svg" => "image/svg+xml",
            _ => "text/plain"
        };
        if (contentType == "text/plain") return Stream.Null;
        var stream = typeof(EmbeddedUi).Assembly.GetManifestResourceStream(Prefix + file.Replace('/', '.'));
        if (stream == null) return Stream.Null;
        if (file is not ("index.html" or "styles/base.css")) return stream;
        using var reader = new StreamReader(stream);
        // LoadRawString has an opaque origin. Embed fonts to avoid cross-origin font requests.
        if (file == "styles/base.css")
        {
            string css = reader.ReadToEnd();
            foreach (string alphabet in new[] { "latin", "cyrillic" })
            {
                string font = $"manrope-{alphabet}-wght-normal.woff2";
                using var input = typeof(EmbeddedUi).Assembly.GetManifestResourceStream(Prefix + "assets.fonts." + font)!;
                using var buffer = new MemoryStream();
                input.CopyTo(buffer);
                css = css.Replace("../assets/fonts/" + font, "data:font/woff2;base64," + Convert.ToBase64String(buffer.ToArray()));
            }
            return new MemoryStream(Encoding.UTF8.GetBytes(css));
        }
        var html = reader.ReadToEnd().Replace("CHANNEL_TOKEN", Channel)
            .Replace("font-src 'self' app:", "font-src data:")
            .Replace("\"./", "\"app://anya/").Replace("'self' app:", "app:");
        return new MemoryStream(Encoding.UTF8.GetBytes(html));
    }
}
