using System.Text;
using AnyaAssistant.Studio;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
var workspace = Environment.GetEnvironmentVariable("ANYA_Workspace__Root");
if (args.Contains("--console"))
{
    using var session = new StudioSession(workspace: workspace);
    void Print(string text, ConsoleColor color)
    {
        if (!Console.IsOutputRedirected) Console.ForegroundColor = color;
        Console.WriteLine(text);
        if (!Console.IsOutputRedirected) Console.ResetColor();
    }
    Print("  ✳  АНЯ    /    ЛОКАЛЬНЫЙ АССИСТЕНТ", ConsoleColor.Cyan);
    Print($"  {StudioSession.Model}  ·  {(await session.Online() ? "Ollama подключена" : "Ollama недоступна")}  ·  /help", ConsoleColor.DarkGray);
    Print($"  {session.Workspace}", ConsoleColor.DarkGray);
    Task<bool> Confirm(string prompt)
    {
        Print(prompt.Replace("\u001b", "") + "\nПодтвердите действие [да/нет]", ConsoleColor.Yellow);
        return Task.FromResult(!Console.IsInputRedirected && Console.ReadLine()?.Trim().ToLowerInvariant() is "да" or "y");
    }
    while (true)
    {
        Console.Write($"\n  {session.User.Chat.Replace("\u001b", "")}  › ");
        var line = Console.ReadLine();
        if (line is null or "/exit") break;
        if (line == "/clear" && !Console.IsOutputRedirected) { Console.Clear(); continue; }
        if (string.IsNullOrWhiteSpace(line)) continue;
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; cancel.Cancel(); };
        Console.CancelKeyPress += onCancel;
        try
        {
            var result = await session.Ask(line, Confirm, cancel.Token);
            foreach (var action in result.Actions) Print("  ↳ " + action, ConsoleColor.DarkGray);
            Print("  Аня  " + result.Text.Replace("\u001b", ""), ConsoleColor.Cyan);
        }
        catch (Exception e) { Print(StudioWeb.Error(e), ConsoleColor.Yellow); }
        finally { Console.CancelKeyPress -= onCancel; }
    }
}
else
{
    await using var app = StudioWeb.Create(workspace);
    await app.StartAsync();
    Console.WriteLine("Аня  ·  " + app.Urls.Single() + "  ·  Ctrl+C для остановки");
    if (args.Contains("--open"))
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(app.Urls.Single()) { UseShellExecute = true });
    await app.WaitForShutdownAsync();
}
