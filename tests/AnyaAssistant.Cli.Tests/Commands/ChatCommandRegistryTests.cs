// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;

namespace AnyaAssistant.Cli.Tests.Commands;
public sealed class ChatCommandRegistryTests
{
    private static ChatCommandRegistry CreateRegistry ()
        => new ([new ClearCommand (), new CloseCommand (), new HelpCommand ()]);

    [Fact]
    public void ExtractCommands_CommandAtStart_ReturnsCommand ()
    {
        IReadOnlyList<IChatCommand> commands = CreateRegistry ().ExtractCommands ("/clear");

        IChatCommand command = commands.Single ();
        Assert.Equal ("/clear", command.Name);
    }

    [Fact]
    public void ExtractCommands_LeadingWhitespace_StillReturnsCommand ()
    {
        IReadOnlyList<IChatCommand> commands = CreateRegistry ().ExtractCommands ("  /help");

        IChatCommand command = commands.Single ();
        Assert.Equal ("/help", command.Name);
    }

    [Fact]
    public void ExtractCommands_CommandInsideText_ReturnsEmpty ()
    {
        IReadOnlyList<IChatCommand> commands =
            CreateRegistry ().ExtractCommands ("вставленный текст /clear и ещё текст");

        Assert.Empty (commands);
    }

    [Fact]
    public void ExtractCommands_CommandAfterText_ReturnsEmpty ()
    {
        IReadOnlyList<IChatCommand> commands =
            CreateRegistry ().ExtractCommands ("привет /help");

        Assert.Empty (commands);
    }

    [Fact]
    public void ExtractCommands_UnknownCommand_ReturnsEmpty ()
    {
        IReadOnlyList<IChatCommand> commands =
            CreateRegistry ().ExtractCommands ("/unknown");

        Assert.Empty (commands);
    }

    [Fact]
    public void BackendCommandsAppearInSuggestionsButAreNotIntercepted ()
    {
        ChatCommandRegistry registry = new ([
            new ClearCommand (),
            new BackendChatCommand ("/mode", "Режим"),
            new BackendChatCommand ("/cloud", "Облако")
        ]);

        Assert.Contains (registry.Suggest ("/m"), command => command.Name == "/mode");
        Assert.Empty (registry.ExtractCommands ("/mode Cloud"));
        Assert.Contains (registry.Commands, command => command.Name == "/cloud");
    }
}
