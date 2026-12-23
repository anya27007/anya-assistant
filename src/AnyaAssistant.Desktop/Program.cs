using System.Runtime.InteropServices;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge;
using Photino.NET;

namespace AnyaAssistant.Desktop;

internal static class Program
{
    private const uint MbIconError = 0x00000010;
    private const uint MbTopMost = 0x00040000;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception error)
        {
            ReportStartupFailure(error);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        using var session = new StudioSession();
        var assets = new EmbeddedUi();
        var window = new PhotinoWindow().SetTitle("Аня · Локальный ассистент").SetSize(1100, 790)
            .SetDevToolsEnabled(false).SetContextMenuEnabled(false).SetGrantBrowserPermissions(false)
            .RegisterCustomSchemeHandler("app", assets.Open);
        var check = args is ["--smoke-test"];
        using var tray = check ? null : new TrayIcon(window, session.DataDirectory);
        using var bridge = new ChatBridge(session, window.SendWebMessage, assets.Channel,
            desktop: tray == null ? null : tray.HandleRequest);
        window.RegisterWebMessageReceivedHandler((sender, json) =>
        {
            _ = Task.Run(() => bridge.ReceiveAsync(json));
        });
        var ready = false;
        if (check)
            bridge.Ready += () => window.Invoke(() => { ready = true; window.Close(); });
        if (tray != null)
        {
            window.RegisterWindowCreatedHandler((_, _) => tray.Attach());
            bridge.Ready += () => window.Invoke(tray.WebReady);
        }
        // Photino 4 не принимает app:// как StartUrl. Стартовый HTML берём из того же
        // обработчика ресурсов, а CSS и JS WebView запрашивает через app://.
        using var html = new StreamReader(assets.Open(window, "app", "app://anya/index.html", out _));
        window.LoadRawString(html.ReadToEnd());
        window.WaitForClose();
        return check && !ready ? 1 : 0;
    }

    /// <summary>
    /// WinExe не должен завершаться молча: пишем журнал в общий каталог данных
    /// и показываем простое окно с путём к нему. Ошибки самого отчёта не важнее запуска.
    /// </summary>
    private static void ReportStartupFailure(Exception error)
    {
        var logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AnyaAssistant", "desktop-error.log");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.AppendAllText(logPath,
                $"{DateTimeOffset.Now:O}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Каталог или файл журнала недоступен — всё равно покажем окно.
        }
        try
        {
            _ = MessageBoxW(IntPtr.Zero,
                "Не удалось запустить Аню." + Environment.NewLine + Environment.NewLine
                + "Подробности в журнале:" + Environment.NewLine + logPath,
                "Аня · Ошибка запуска", MbIconError | MbTopMost);
        }
        catch (Exception)
        {
            // Даже окно может быть недоступно (например, нет интерактивной сессии).
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);
}
