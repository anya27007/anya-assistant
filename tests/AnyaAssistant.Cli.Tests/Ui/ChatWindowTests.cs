// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Ui;

using Terminal.Gui.App;
using Terminal.Gui.Editor;

namespace AnyaAssistant.Cli.Tests.Ui;

public sealed class ChatWindowTests
{
    [Fact]
    public void Constructor_UsesSingleLineEditorAsInput ()
    {
        IApplication app = Substitute.For<IApplication> ();
        ChatCommandRegistry commands = new (ChatCommands.CreateDefault ());

        using ChatWindow window = new (app, commands);

        FieldInfo? field = typeof (ChatWindow).GetField ("_input", BindingFlags.Instance | BindingFlags.NonPublic);
        Editor input = Assert.IsType<Editor> (field?.GetValue (window));
        Assert.False (input.Multiline);
        Assert.False (input.WordWrap);
    }

    [Fact]
    public void ClearHistory_ReturnsToWelcomeScreen ()
    {
        IApplication app = Substitute.For<IApplication> ();
        app.When (x => x.Invoke (Arg.Any<Action> ())).Do (call => call.Arg<Action> () ());
        ChatCommandRegistry commands = new (ChatCommands.CreateDefault ());

        using ChatWindow window = new (app, commands);

        window.AddUserMessage ("привет");
        window.ClearHistory ();

        FieldInfo? welcome = typeof (ChatWindow).GetField ("_isWelcome", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True ((bool) welcome!.GetValue (window)!);
    }

    [Fact]
    public async Task SendAsync_EmbeddedCommand_ExecutesCommandAndClearsInput ()
    {
        IApplication app = Substitute.For<IApplication> ();
        app.When (x => x.Invoke (Arg.Any<Action> ())).Do (call => call.Arg<Action> () ());
        ChatCommandRegistry commands = new (ChatCommands.CreateDefault ());

        using ChatWindow window = new (app, commands);

        FieldInfo? inputField = typeof (ChatWindow).GetField ("_input", BindingFlags.Instance | BindingFlags.NonPublic);
        Editor input = (Editor) inputField!.GetValue (window)!;
        input.Text = "привет /help привет";

        MethodInfo? send = typeof (ChatWindow).GetMethod ("SendAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        await (Task) send!.Invoke (window, null)!;

        Assert.Equal (string.Empty, input.Text);

        string entries = ReadEntryTexts (window);
        Assert.Contains ("/help", entries, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UpdateSuggestions_EmbeddedToken_ShowsMatchingCommands ()
    {
        IApplication app = Substitute.For<IApplication> ();
        app.When (x => x.Invoke (Arg.Any<Action> ())).Do (call => call.Arg<Action> () ());
        ChatCommandRegistry commands = new (ChatCommands.CreateDefault ());

        using ChatWindow window = new (app, commands);

        Editor input = GetInput (window);
        input.Text = "привет /he";
        input.CaretOffset = input.Text.Length;

        Invoke (window, "OnInputContentChanged");

        List<string> names = GetSuggestions (window).Select (command => command.Name).ToList ();
        Assert.Contains ("/help", names);

        object commandList = GetField (window, "_commandList");
        Assert.True ((bool) commandList.GetType ().GetProperty ("Visible")!.GetValue (commandList)!);
    }

    [Fact]
    public async Task SendAsync_EmbeddedTokenWithSuggestion_CompletesCommandOnFirstEnter ()
    {
        IApplication app = Substitute.For<IApplication> ();
        app.When (x => x.Invoke (Arg.Any<Action> ())).Do (call => call.Arg<Action> () ());
        ChatCommandRegistry commands = new (ChatCommands.CreateDefault ());

        using ChatWindow window = new (app, commands);

        Editor input = GetInput (window);
        input.Text = "привет /he";
        input.CaretOffset = input.Text.Length;
        Invoke (window, "OnInputContentChanged");

        await InvokeSendAsync (window);

        Assert.Equal ("привет /help", input.Text);

        await InvokeSendAsync (window);

        Assert.Equal (string.Empty, input.Text);
        Assert.Contains ("/help", ReadEntryTexts (window), StringComparison.OrdinalIgnoreCase);
    }

    private static Editor GetInput (ChatWindow window)
        => (Editor) GetField (window, "_input");

    private static object GetField (ChatWindow window, string name)
        => typeof (ChatWindow).GetField (name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue (window)!;

    private static List<IChatCommand> GetSuggestions (ChatWindow window)
        => ((System.Collections.IEnumerable) GetField (window, "_suggestions"))
            .Cast<IChatCommand> ()
            .ToList ();

    private static void Invoke (ChatWindow window, string method)
        => typeof (ChatWindow).GetMethod (method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke (window, null);

    private static Task InvokeSendAsync (ChatWindow window)
        => (Task) typeof (ChatWindow).GetMethod ("SendAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke (window, null)!;

    private static string ReadEntryTexts (ChatWindow window)
    {
        FieldInfo? field = typeof (ChatWindow).GetField ("_entries", BindingFlags.Instance | BindingFlags.NonPublic);
        System.Collections.IEnumerable entries = (System.Collections.IEnumerable) field!.GetValue (window)!;
        List<string> texts = [];

        foreach (object entry in entries)
        {
            PropertyInfo? text = entry.GetType ().GetProperty ("Text");
            texts.Add ((string) text!.GetValue (entry)!);
        }

        return string.Join (Environment.NewLine, texts);
    }
}
