using AnyaAssistant.Studio;
using Photino.NET;

namespace AnyaAssistant.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = StudioWeb.Create(Environment.GetEnvironmentVariable("ANYA_Workspace__Root"));
        try
        {
            app.StartAsync().GetAwaiter().GetResult();
            var window = new PhotinoWindow().SetTitle("Аня · Локальный ассистент").SetSize(1100, 790);
            window.Load(app.Urls.Single());
            window.WaitForClose();
        }
        finally
        {
            app.StopAsync().GetAwaiter().GetResult();
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
