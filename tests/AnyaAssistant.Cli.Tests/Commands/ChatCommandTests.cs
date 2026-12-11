// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class ChatCommandTests
{
    [Fact]
    public async Task HelpCommand_WritesCommandListThroughHost ()
    {
        IChatCommandHost host = Substitute.For<IChatCommandHost> ();
        IChatCommand[] commands = [new HelpCommand (), new ClearCommand (), new CloseCommand ()];
        ChatCommandContext context = new (host, commands, string.Empty);

        await new HelpCommand ().ExecuteAsync (context, CancellationToken.None);

        string text = GetWrittenText (host);
        Assert.Contains ("/help", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains ("/clear", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains ("/close", text, StringComparison.OrdinalIgnoreCase);
        host.DidNotReceive ().ClearHistory ();
        host.DidNotReceive ().Close ();
    }

    [Fact]
    public async Task ClearCommand_WithoutArguments_ClearsHistory ()
    {
        IChatCommandHost host = Substitute.For<IChatCommandHost> ();
        ChatCommandContext context = new (host, ChatCommands.CreateDefault (), string.Empty);

        await new ClearCommand ().ExecuteAsync (context, CancellationToken.None);

        host.Received (1).ClearHistory ();
        host.DidNotReceive ().Close ();
        host.DidNotReceive ().WriteSystemMessage (Arg.Any<string> ());
    }

    [Fact]
    public async Task ClearCommand_WithArguments_DoesNotClearHistoryAndWritesError ()
    {
        IChatCommandHost host = Substitute.For<IChatCommandHost> ();
        ChatCommandContext context = new (host, ChatCommands.CreateDefault (), "foo");

        await new ClearCommand ().ExecuteAsync (context, CancellationToken.None);

        host.DidNotReceive ().ClearHistory ();
        host.DidNotReceive ().Close ();
        host.Received (1).WriteSystemMessage (Arg.Any<string> ());
    }

    [Fact]
    public async Task CloseCommand_WithoutArguments_ClosesChat ()
    {
        IChatCommandHost host = Substitute.For<IChatCommandHost> ();
        ChatCommandContext context = new (host, ChatCommands.CreateDefault (), string.Empty);

        await new CloseCommand ().ExecuteAsync (context, CancellationToken.None);

        host.Received (1).Close ();
        host.DidNotReceive ().ClearHistory ();
        host.DidNotReceive ().WriteSystemMessage (Arg.Any<string> ());
    }

    [Fact]
    public async Task CloseCommand_WithArguments_DoesNotCloseAndWritesError ()
    {
        IChatCommandHost host = Substitute.For<IChatCommandHost> ();
        ChatCommandContext context = new (host, ChatCommands.CreateDefault (), "foo");

        await new CloseCommand ().ExecuteAsync (context, CancellationToken.None);

        host.DidNotReceive ().Close ();
        host.DidNotReceive ().ClearHistory ();
        host.Received (1).WriteSystemMessage (Arg.Any<string> ());
    }

    private static string GetWrittenText (IChatCommandHost host)
        => string.Join (
            Environment.NewLine,
            host.ReceivedCalls ()
                .Where (call => call.GetMethodInfo ().Name == nameof (IChatCommandHost.WriteSystemMessage))
                .Select (call => call.GetArguments ()[0] as string ?? string.Empty));
}
