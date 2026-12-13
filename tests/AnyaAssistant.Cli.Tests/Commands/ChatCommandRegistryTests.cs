// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;

namespace AnyaAssistant.Cli.Tests.Commands;

[TestClass]
public sealed class ChatCommandRegistryTests
{
    private static ChatCommandRegistry CreateRegistry ()
        => new ([new ClearCommand (), new CloseCommand (), new HelpCommand ()]);

    [TestMethod]
    public void ExtractCommands_CommandAtStart_ReturnsCommand ()
    {
        IReadOnlyList<IChatCommand> commands = CreateRegistry ().ExtractCommands ("/clear");

        IChatCommand command = commands.Single ();
        Assert.AreEqual ("/clear", command.Name);
    }

    [TestMethod]
    public void ExtractCommands_LeadingWhitespace_StillReturnsCommand ()
    {
        IReadOnlyList<IChatCommand> commands = CreateRegistry ().ExtractCommands ("  /help");

        IChatCommand command = commands.Single ();
        Assert.AreEqual ("/help", command.Name);
    }

    [TestMethod]
    public void ExtractCommands_CommandInsideText_ReturnsEmpty ()
    {
        IReadOnlyList<IChatCommand> commands =
            CreateRegistry ().ExtractCommands ("вставленный текст /clear и ещё текст");

        Assert.IsEmpty (commands);
    }

    [TestMethod]
    public void ExtractCommands_CommandAfterText_ReturnsEmpty ()
    {
        IReadOnlyList<IChatCommand> commands =
            CreateRegistry ().ExtractCommands ("привет /help");

        Assert.IsEmpty (commands);
    }

    [TestMethod]
    public void ExtractCommands_UnknownCommand_ReturnsEmpty ()
    {
        IReadOnlyList<IChatCommand> commands =
            CreateRegistry ().ExtractCommands ("/unknown");

        Assert.IsEmpty (commands);
    }
}
