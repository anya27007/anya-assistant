// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Input;

namespace AnyaAssistant.Cli.Tests.Input;

public sealed class CliArgumentParserTests
{
    private readonly CliArgumentParser _parser = new ();

    [Fact]
    public void TryParse_NoArguments_ReturnsInteractive ()
    {
        bool result = _parser.TryParse ([], out CliInvocation? invocation, out string? error);

        Assert.True (result);
        Assert.Null (error);
        Assert.NotNull (invocation);
        Assert.Equal (CliAction.Interactive, invocation.Action);
        Assert.Null (invocation.CommandName);
        Assert.Empty (invocation.Arguments);
    }

    [Fact]
    public void TryParse_Chat_ReturnsInteractive ()
    {
        bool result = _parser.TryParse (["chat"], out CliInvocation? invocation, out string? error);

        Assert.True (result);
        Assert.Null (error);
        Assert.NotNull (invocation);
        Assert.Equal (CliAction.Interactive, invocation.Action);
        Assert.Null (invocation.CommandName);
        Assert.Empty (invocation.Arguments);
    }

    [Fact]
    public void TryParse_ChatWithArgument_ReturnsError ()
    {
        bool result = _parser.TryParse (["chat", "x"], out CliInvocation? invocation, out string? error);

        Assert.False (result);
        Assert.Null (invocation);
        Assert.NotNull (error);
        Assert.NotEmpty (error);
    }

    [Theory]
    [InlineData ("help")]
    [InlineData ("--help")]
    [InlineData ("-h")]
    public void TryParse_HelpSwitch_ReturnsHelp (string argument)
    {
        bool result = _parser.TryParse ([argument], out CliInvocation? invocation, out string? error);

        Assert.True (result);
        Assert.Null (error);
        Assert.NotNull (invocation);
        Assert.Equal (CliAction.Help, invocation.Action);
        Assert.Null (invocation.CommandName);
    }

    [Theory]
    [InlineData ("version")]
    [InlineData ("--version")]
    [InlineData ("-V")]
    public void TryParse_VersionSwitch_ReturnsVersion (string argument)
    {
        bool result = _parser.TryParse ([argument], out CliInvocation? invocation, out string? error);

        Assert.True (result);
        Assert.Null (error);
        Assert.NotNull (invocation);
        Assert.Equal (CliAction.Version, invocation.Action);
        Assert.Null (invocation.CommandName);
    }

    [Fact]
    public void TryParse_KnownCommand_ReturnsCommandWithoutArguments ()
    {
        bool result = _parser.TryParse (["foo"], out CliInvocation? invocation, out string? error);

        Assert.True (result);
        Assert.Null (error);
        Assert.NotNull (invocation);
        Assert.Equal (CliAction.Command, invocation.Action);
        Assert.Equal ("foo", invocation.CommandName);
        Assert.Empty (invocation.Arguments);
    }

    [Fact]
    public void TryParse_CommandWithArguments_ReturnsCommandAndArguments ()
    {
        bool result = _parser.TryParse (["foo", "a", "b"], out CliInvocation? invocation, out string? error);

        Assert.True (result);
        Assert.Null (error);
        Assert.NotNull (invocation);
        Assert.Equal (CliAction.Command, invocation.Action);
        Assert.Equal ("foo", invocation.CommandName);
        Assert.Equal (new[] { "a", "b" }, invocation.Arguments);
    }

    [Fact]
    public void TryParse_UnknownOption_ReturnsError ()
    {
        bool result = _parser.TryParse (["--bad"], out CliInvocation? invocation, out string? error);

        Assert.False (result);
        Assert.Null (invocation);
        Assert.NotNull (error);
        Assert.NotEmpty (error);
    }

    [Fact]
    public void TryParse_EmptyFirstArgument_ReturnsError ()
    {
        bool result = _parser.TryParse ([""], out CliInvocation? invocation, out string? error);

        Assert.False (result);
        Assert.Null (invocation);
        Assert.NotNull (error);
        Assert.NotEmpty (error);
    }

    [Fact]
    public void TryParse_TooManyArguments_ReturnsError ()
    {
        string[] arguments = Enumerable.Range (0, CliArgumentParser.MaxArguments + 1)
            .Select (index => $"arg{index}")
            .ToArray ();

        bool result = _parser.TryParse (arguments, out CliInvocation? invocation, out string? error);

        Assert.False (result);
        Assert.Null (invocation);
        Assert.NotNull (error);
        Assert.NotEmpty (error);
    }

    [Fact]
    public void TryParse_ArgumentTooLong_ReturnsError ()
    {
        string argument = new ('x', CliArgumentParser.MaxArgumentLength + 1);

        bool result = _parser.TryParse ([argument], out CliInvocation? invocation, out string? error);

        Assert.False (result);
        Assert.Null (invocation);
        Assert.NotNull (error);
        Assert.NotEmpty (error);
    }

    [Theory]
    [InlineData ("help", "extra")]
    [InlineData ("--help", "extra")]
    [InlineData ("-h", "extra")]
    [InlineData ("version", "extra")]
    [InlineData ("--version", "extra")]
    [InlineData ("-V", "extra")]
    public void TryParse_HelpOrVersionWithExtraArgument_ReturnsError (string command, string extra)
    {
        bool result = _parser.TryParse ([command, extra], out CliInvocation? invocation, out string? error);

        Assert.False (result);
        Assert.Null (invocation);
        Assert.NotNull (error);
        Assert.NotEmpty (error);
    }
}
