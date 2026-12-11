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
}
