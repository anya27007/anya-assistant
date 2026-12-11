// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class ChatCommandsTests
{
    [Theory]
    [InlineData ("/help")]
    [InlineData ("/clear")]
    [InlineData ("/close")]
    public void CreateDefault_ContainsWellKnownCommands (string name)
    {
        IReadOnlyList<IChatCommand> commands = ChatCommands.CreateDefault ();

        Assert.Contains (commands, command => command.Name.Equals (name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CreateDefault_ReturnsDistinctCommands ()
    {
        IReadOnlyList<IChatCommand> commands = ChatCommands.CreateDefault ();

        Assert.Equal (commands.Count, commands.Select (command => command.Name).Distinct (StringComparer.OrdinalIgnoreCase).Count ());
    }
}
