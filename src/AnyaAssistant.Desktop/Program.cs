using AnyaAssistant.Studio;
using AnyaAssistant.UiBridge;
using Photino.NET;

namespace AnyaAssistant.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        using var session = new StudioSession();
        var assets = new EmbeddedUi();
        var window = new PhotinoWindow().SetTitle("Аня · Локальный ассистент").SetSize(1100, 790)
            .SetDevToolsEnabled(false).SetContextMenuEnabled(false).SetGrantBrowserPermissions(false)
            .RegisterCustomSchemeHandler("app", assets.Open);
        using var bridge = new ChatBridge(session, window.SendWebMessage, assets.Channel);
        window.RegisterWebMessageReceivedHandler((sender, json) =>
        {
            _ = Task.Run(() => bridge.ReceiveAsync(json));
        });
        var check = args is ["--smoke-test"];
        var ready = false;
        if (check)
            bridge.Ready += () => window.Invoke(() => { ready = true; window.Close(); });
        // Photino 4 не принимает app:// как StartUrl. Стартовый HTML берём из того же
        // обработчика ресурсов, а CSS и JS WebView запрашивает через app://.
        using var html = new StreamReader(assets.Open(window, "app", "app://anya/index.html", out _));
        window.LoadRawString(html.ReadToEnd());
        window.WaitForClose();
        return check && !ready ? 1 : 0;
    }
}
