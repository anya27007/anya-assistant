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
            "app://anya/orb.js" or "app://anya/app.js" => "text/javascript",
            _ => "text/plain"
        };
        if (contentType == "text/plain") return Stream.Null;
        var file = url["app://anya/".Length..];
        var stream = typeof(EmbeddedUi).Assembly.GetManifestResourceStream("AnyaAssistant.Desktop.WebUI." + file)!;
        if (file != "index.html") return stream;
        using var reader = new StreamReader(stream);
        return new MemoryStream(Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace("CHANNEL_TOKEN", Channel)));
    }
}
