// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class ChatCommandRegistryTests
{
    private static ChatCommandRegistry CreateRegistry (params string[] names)
        => new (names.Select (name => (IChatCommand)new FakeChatCommand (name)));

    [Theory]
    [InlineData ("/clear")]
    [InlineData ("clear")]
    [InlineData ("/CLEAR")]
    [InlineData ("CLEAR")]
    public void Find_MatchesExactNameIgnoringCaseAndLeadingSlash (string name)
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        IChatCommand? found = registry.Find (name);

        Assert.NotNull (found);
        Assert.Equal ("/clear", found.Name);
    }

    [Theory]
    [InlineData ("/unknown")]
    [InlineData ("unknown")]
    [InlineData ("")]
    [InlineData ("/")]
    public void Find_UnknownOrEmptyName_ReturnsNull (string name)
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        Assert.Null (registry.Find (name));
    }

    [Fact]
    public void Commands_ExposesRegisteredCommandsInOrder ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        Assert.Equal (new[] { "/help", "/clear", "/close" }, registry.Commands.Select (command => command.Name));
    }

    [Theory]
    [InlineData ("/cl", new[] { "/clear", "/close" })]
    [InlineData ("cl", new[] { "/clear", "/close" })]
    [InlineData ("/CL", new[] { "/clear", "/close" })]
    [InlineData ("/h", new[] { "/help" })]
    public void Suggest_ReturnsCommandsMatchingPrefix (string prefix, string[] expected)
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close", "/run");

        IReadOnlyList<IChatCommand> suggestions = registry.Suggest (prefix);

        Assert.Equal (expected, suggestions.Select (command => command.Name));
    }

    [Fact]
    public void Suggest_EmptyOrWhitespacePrefix_ReturnsEmpty ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        Assert.Empty (registry.Suggest (string.Empty));
        Assert.Empty (registry.Suggest ("   "));
    }

    [Fact]
    public void Suggest_NoMatches_ReturnsEmpty ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        Assert.Empty (registry.Suggest ("/zzz"));
    }

    [Fact]
    public void Suggest_ReturnsAtMostMaxSuggestions ()
    {
        ChatCommandRegistry registry = CreateRegistry (
            "/c1", "/c2", "/c3", "/c4", "/c5", "/c6", "/c7");

        IReadOnlyList<IChatCommand> suggestions = registry.Suggest ("/c");

        Assert.Equal (ChatCommandRegistry.MaxSuggestions, suggestions.Count);
        Assert.Equal (5, ChatCommandRegistry.MaxSuggestions);
    }

    [Fact]
    public void TryParse_ExactCommandWithoutArguments_ReturnsCommandAndEmptyArguments ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        bool result = registry.TryParse ("/clear", out IChatCommand? command, out string arguments);

        Assert.True (result);
        Assert.NotNull (command);
        Assert.Equal ("/clear", command.Name);
        Assert.Equal (string.Empty, arguments);
    }

    [Fact]
    public void TryParse_CommandWithArguments_SplitsNameAndArguments ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        bool result = registry.TryParse ("/clear   foo bar", out IChatCommand? command, out string arguments);

        Assert.True (result);
        Assert.NotNull (command);
        Assert.Equal ("/clear", command.Name);
        Assert.Equal ("foo bar", arguments);
        Assert.DoesNotContain ("foo", command.Name);
    }

    [Fact]
    public void TryParse_SingleArgument_ReturnsArgument ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        bool result = registry.TryParse ("/clear foo", out IChatCommand? command, out string arguments);

        Assert.True (result);
        Assert.NotNull (command);
        Assert.Equal ("/clear", command.Name);
        Assert.Equal ("foo", arguments);
    }

    [Fact]
    public void TryParse_SurroundingWhitespace_IsTrimmed ()
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        bool result = registry.TryParse ("  /clear   foo   ", out IChatCommand? command, out string arguments);

        Assert.True (result);
        Assert.NotNull (command);
        Assert.Equal ("/clear", command.Name);
        Assert.Equal ("foo", arguments);
    }

    [Theory]
    [InlineData ("/unknown")]
    [InlineData ("unknown")]
    [InlineData ("hello world")]
    [InlineData ("")]
    [InlineData ("   ")]
    public void TryParse_UnknownOrNonSlashInput_ReturnsFalse (string input)
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        bool result = registry.TryParse (input, out IChatCommand? command, out string arguments);

        Assert.False (result);
        Assert.Null (command);
        Assert.Equal (string.Empty, arguments);
    }

    [Theory]
    [InlineData ("привет /help привет", new[] { "/help" })]
    [InlineData ("/clear", new[] { "/clear" })]
    [InlineData ("  /HELP  ", new[] { "/help" })]
    [InlineData ("/help /clear /close", new[] { "/help", "/clear", "/close" })]
    [InlineData ("текст /clear ещё текст /help", new[] { "/clear", "/help" })]
    [InlineData ("/clear /clear", new[] { "/clear", "/clear" })]
    public void ExtractCommands_FindsKnownCommandsInOrder (string input, string[] expected)
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        IReadOnlyList<IChatCommand> found = registry.ExtractCommands (input);

        Assert.Equal (expected, found.Select (command => command.Name));
    }

    [Theory]
    [InlineData ("привет мир")]
    [InlineData ("help clear")]
    [InlineData ("/unknown")]
    [InlineData ("/unknown /help2")]
    [InlineData ("")]
    [InlineData ("   ")]
    public void ExtractCommands_TextWithoutKnownCommands_ReturnsEmpty (string input)
    {
        ChatCommandRegistry registry = CreateRegistry ("/help", "/clear", "/close");

        Assert.Empty (registry.ExtractCommands (input));
    }

    private sealed class FakeChatCommand : IChatCommand
    {
        public FakeChatCommand (string name)
        {
            Name = name;
        }

        public string Name { get; }

        public string Description => "fake chat command";

        public ValueTask ExecuteAsync (ChatCommandContext context, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
    }
}
