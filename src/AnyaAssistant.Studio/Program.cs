using System.Text;
using AnyaAssistant.Studio;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
var workspace = Environment.GetEnvironmentVariable("ANYA_Workspace__Root");
if (args.Contains("--console"))
{
    using var session = new StudioSession(workspace: workspace);
    using var lifetime = new CancellationTokenSource();
    var warming = session.Warmup(lifetime.Token);
    const string pink = "\u001b[38;2;255;132;180m";
    const string gray = "\u001b[38;2;172;166;174m";
    const string reset = "\u001b[0m";
    void Color(string code) { if (!Console.IsOutputRedirected) Console.Write(code); }
    void Print(string text, ConsoleColor color)
    {
        Color(color == ConsoleColor.DarkGray ? gray : pink);
        Console.WriteLine(text);
        Color(reset);
    }
    Print("  ◖●◗   А Н Я    ───    ГОЛОСОВАЯ СТУДИЯ", ConsoleColor.Magenta);
    Print($"  {StudioSession.Model}  ·  {(await session.Online() ? "Ollama подключена" : "Ollama недоступна")}  ·  /help", ConsoleColor.DarkGray);
    Print($"  {session.Workspace}", ConsoleColor.DarkGray);
    Task<bool> Confirm(string prompt)
    {
        Print(prompt.Replace("\u001b", "") + "\nПодтвердите действие [да/нет]", ConsoleColor.Yellow);
        return Task.FromResult(!Console.IsInputRedirected && Console.ReadLine()?.Trim().ToLowerInvariant() is "да" or "y");
    }
    Print("  Голосовой режим доступен в окне и на сайте.", ConsoleColor.DarkGray);
    while (true)
    {
        Color(gray);
        Console.Write($"\n  {session.User.Chat.Replace("\u001b", "")}");
        Color(pink);
        Console.Write("  › ");
        Color(reset);
        var line = Console.ReadLine();
        if (line is null or "/exit") break;
        if (line == "/clear" && !Console.IsOutputRedirected) { Console.Clear(); continue; }
        if (string.IsNullOrWhiteSpace(line)) continue;
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; cancel.Cancel(); };
        Console.CancelKeyPress += onCancel;
        try
        {
            var streamed = false;
            if (session.Phase == "loading" && !LiveChat.IsCommand(LiveChat.Normalize(line)))
                Print("  Загрузка GPT-OSS · при первом запуске до нескольких минут · Ctrl+C отменяет запрос", ConsoleColor.DarkGray);
            var result = await session.Ask(line, Confirm, cancel.Token, chunk =>
            {
                if (!streamed) { Color(pink); Console.Write("  Аня  "); Color(reset); streamed = true; }
                Console.Write(chunk.Replace("\u001b", ""));
                return Task.CompletedTask;
            });
            if (streamed) { Console.WriteLine(); continue; }
            foreach (var action in result.Actions) Print("  ↳ " + action, ConsoleColor.DarkGray);
            Print("  Аня  " + result.Text.Replace("\u001b", ""), ConsoleColor.Magenta);
        }
        catch (Exception e) { Print(StudioWeb.Error(e), ConsoleColor.Yellow); }
        finally { Console.CancelKeyPress -= onCancel; }
    }
    lifetime.Cancel();
    await warming;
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
