// SPDX-License-Identifier: GPL-3.0-or-later

using Terminal.Gui.Editor;

namespace AnyaAssistant.Cli.Tests.Ui;

public sealed class EditorInputTests
{
    [Fact]
    public void SingleLineEditor_RaisesContentChangedAndKeepsText ()
    {
        Editor editor = new ()
        {
            Multiline = false,
            WordWrap = false
        };

        bool changed = false;
        editor.ContentChanged += (_, _) => changed = true;

        editor.Text = "привет";

        Assert.Equal ("привет", editor.Text);
        Assert.True (changed);
    }
}
