// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Runtime;

internal static class StudioConsole
{
    public static async Task Run()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        using var session = new StudioSession();
        const string pink = "\u001b[38;2;255;132;180m";
        const string gray = "\u001b[38;2;172;166;174m";
        const string reset = "\u001b[0m";
        void Color(string code) { if (!Console.IsOutputRedirected) Console.Write(code); }
        void Print(string text, ConsoleColor color)
        {
            Color(color == ConsoleColor.DarkGray ? gray : pink);
            Console.WriteLine(TerminalText.Sanitize(text));
            Color(reset);
        }
        Print("  ◖●◗   А Н Я    ───    ГОЛОСОВАЯ СТУДИЯ", ConsoleColor.Magenta);
        Print($"  {session.Mode} {session.Model} · /help", ConsoleColor.DarkGray);
        Print($"  {session.Workspace}", ConsoleColor.DarkGray);
        Task<bool> Confirm(string prompt)
        {
            Print(prompt + "\nПодтвердите действие [да/нет]", ConsoleColor.Yellow);
            return Task.FromResult(!Console.IsInputRedirected && Console.ReadLine()?.Trim().ToLowerInvariant() is "да" or "y");
        }
        Print("  Голосовой режим доступен в окне Photino.", ConsoleColor.DarkGray);
        while (true)
        {
            Color(gray);
            Console.Write($"\n  {TerminalText.Sanitize(session.User.Chat)}");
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
                var result = await session.Ask(line, Confirm, cancel.Token, chunk =>
                {
                    if (!streamed) { Color(pink); Console.Write("  Аня  "); Color(reset); streamed = true; }
                    Console.Write(TerminalText.Sanitize(chunk));
                    return Task.CompletedTask;
                });
                if (streamed) { Console.WriteLine(); continue; }
                foreach (var action in result.Actions) Print("  ↳ " + action, ConsoleColor.DarkGray);
                Color(pink);
                Console.Write("  Аня  ");
                Color(reset);
                Console.WriteLine(TerminalMarkdown.Render(result.Text, !Console.IsOutputRedirected));
            }
            catch (Exception e) { Print(SessionErrors.Error(e), ConsoleColor.Yellow); }
            finally { Console.CancelKeyPress -= onCancel; }
        }
    }
}
