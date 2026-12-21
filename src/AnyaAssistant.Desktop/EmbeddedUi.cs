using System.Security.Cryptography;
using System.Text;

namespace AnyaAssistant.Desktop;

internal sealed class EmbeddedUi
{
    public string Channel { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public Stream Open(object sender, string scheme, string url, out string contentType)
    {
        contentType = url switch
        {
            "app://anya/index.html" => "text/html",
            "app://anya/styles.css" => "text/css",
            "app://anya/orb.js" or "app://anya/app.js" or "app://anya/commands.js" => "text/javascript",
            _ when url.StartsWith("app://anya/img", StringComparison.Ordinal)
                && url.EndsWith(".svg", StringComparison.Ordinal) => "image/svg+xml",
            _ => "text/plain"
        };
        if (contentType == "text/plain") return Stream.Null;
        var file = url["app://anya/".Length..];
        var stream = typeof(EmbeddedUi).Assembly.GetManifestResourceStream("AnyaAssistant.Desktop.WebUI." + file);
        if (stream == null) return Stream.Null;
        if (file is not ("index.html" or "styles.css")) return stream;
        using var reader = new StreamReader(stream);
        // LoadRawString has an opaque origin. Embed fonts to avoid cross-origin font requests.
        if (file == "styles.css")
        {
            string css = reader.ReadToEnd();
            foreach (string alphabet in new[] { "latin", "cyrillic" })
            {
                string font = $"manrope-{alphabet}-wght-normal.woff2";
                using var input = typeof(EmbeddedUi).Assembly.GetManifestResourceStream("AnyaAssistant.Desktop.WebUI." + font)!;
                using var buffer = new MemoryStream();
                input.CopyTo(buffer);
                css = css.Replace(font, "data:font/woff2;base64," + Convert.ToBase64String(buffer.ToArray()));
            }
            return new MemoryStream(Encoding.UTF8.GetBytes(css));
        }
        var html = reader.ReadToEnd().Replace("CHANNEL_TOKEN", Channel)
            .Replace("font-src 'self' app:", "font-src data:")
            .Replace("\"./", "\"app://anya/").Replace("'self' app:", "app:");
        return new MemoryStream(Encoding.UTF8.GetBytes(html));
    }
}
