using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.CommandOnly;
using AnyaAssistant.Infrastructure.Persistence;
using AnyaAssistant.Platform.Applications;
using AnyaAssistant.Plugins.System.Tools;
using AnyaAssistant.UiBridge;
using Photino.NET;

namespace AnyaAssistant.Desktop;

internal static class Program
{
    private static string Resource(string name)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AnyaAssistant.Desktop.WebUI." + name)
            ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [STAThread]
    private static void Main()
    {
        var registry = new ToolRegistry();
        registry.Register(new GetDateTimeTool());
        registry.Register(new OpenAppTool(ApplicationCatalog.CreateForWindows()));
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnyaAssistant");
        var agent = new AgentService(new CommandOnlyBrain(), registry, new PermissionService(new RiskClassifier()),
            store: new ConversationStore(directory, Environment.GetEnvironmentVariable("ANYA_Session__Name")));
        var window = new PhotinoWindow().SetTitle("Аня").SetSize(860, 680);
        var bridge = new ChatBridge(agent, json => window.Invoke(() => window.SendWebMessage(json)));
        window.RegisterWebMessageReceivedHandler((sender, message) =>
        {
            _ = Task.Run(() => bridge.ReceiveAsync(message));
        });
        window.LoadRawString(Resource("index.html")
            .Replace("/*styles*/", Resource("styles.css"))
            .Replace("/*script*/", Resource("app.js")));
        window.WaitForClose();
    }
}
