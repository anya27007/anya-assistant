// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Tests.Input;
public sealed class CliArgumentParserTests
{
    private readonly CliArgumentParser _parser = new ();

    [Fact]
    public void Parse_OptionBeforeCommand_RemovesOptionFromCommandArguments ()
    {
        CliParseResult result = _parser.Parse (["--json", "run", "file.txt"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Command, result.Invocation.Action);
        Assert.Equal ("run", result.Invocation.CommandName);
        Assert.Equal (new[] { "file.txt" }, result.Invocation.Arguments.ToArray ());
        Assert.True (result.Invocation.Options.Json);
    }

    [Fact]
    public void Parse_OptionAfterCommand_RemovesOptionFromCommandArguments ()
    {
        CliParseResult result = _parser.Parse (["run", "file.txt", "--json"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Command, result.Invocation.Action);
        Assert.Equal ("run", result.Invocation.CommandName);
        Assert.Equal (new[] { "file.txt" }, result.Invocation.Arguments.ToArray ());
        Assert.True (result.Invocation.Options.Json);
    }

    [Fact]
    public void Parse_EndOfOptions_PassesEverythingAfterMarkerToCommand ()
    {
        CliParseResult result = _parser.Parse (["run", "--", "--json", "--no-color"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Command, result.Invocation.Action);
        Assert.Equal ("run", result.Invocation.CommandName);
        Assert.Equal (new[] { "--json", "--no-color" }, result.Invocation.Arguments.ToArray ());
        Assert.False (result.Invocation.Options.Json);
        Assert.False (result.Invocation.Options.NoColor);
    }

    [Fact]
    public void Parse_EndOfOptions_DoesNotDisableEarlierOptions ()
    {
        CliParseResult result = _parser.Parse (["--json", "--", "run", "--no-color"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal ("run", result.Invocation.CommandName);
        Assert.Equal (new[] { "--no-color" }, result.Invocation.Arguments.ToArray ());
        Assert.True (result.Invocation.Options.Json);
        Assert.False (result.Invocation.Options.NoColor);
    }

    [Fact]
    public void Parse_MissingValue_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["--config"]);

        Assert.False (result.IsSuccess);
        Assert.Null (result.Invocation);
        Assert.NotNull (result.Error);
        Assert.Contains ("--config", result.Error);
        Assert.Contains ("значение", result.Error);
    }

    [Fact]
    public void Parse_MissingValueAfterCommand_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["run", "--data-dir"]);

        Assert.False (result.IsSuccess);
        Assert.NotNull (result.Error);
        Assert.Contains ("--data-dir", result.Error);
    }

    [Fact]
    public void Parse_MissingValueBeforeJson_StillReportsJsonOption ()
    {
        CliParseResult result = _parser.Parse (["--config", "--json"]);

        Assert.False (result.IsSuccess);
        Assert.True (result.Options.Json);
        Assert.NotNull (result.Error);
        Assert.Contains ("--config", result.Error);
    }

    [Fact]
    public void Parse_EmptyValue_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["--config", ""]);

        Assert.False (result.IsSuccess);
        Assert.NotNull (result.Error);
        Assert.Contains ("--config", result.Error);
    }

    [Fact]
    public void Parse_ValueStartingWithDash_IsAccepted ()
    {
        CliParseResult result = _parser.Parse (["--config", "-custom.json", "run", "file.txt"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal ("-custom.json", result.Invocation.Options.ConfigPath);
        Assert.Equal ("run", result.Invocation.CommandName);
        Assert.Equal (new[] { "file.txt" }, result.Invocation.Arguments.ToArray ());
    }

    [Fact]
    public void Parse_UnknownOption_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["--unknown"]);

        Assert.False (result.IsSuccess);
        Assert.Null (result.Invocation);
        Assert.NotNull (result.Error);
        Assert.Contains ("--unknown", result.Error);
    }

    [Fact]
    public void Parse_UnknownOptionAfterCommand_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["run", "--force"]);

        Assert.False (result.IsSuccess);
        Assert.NotNull (result.Error);
        Assert.Contains ("--force", result.Error);
    }

    [Fact]
    public void Parse_RepeatedLogLevel_LastValueWins ()
    {
        CliParseResult result = _parser.Parse (["--log-level", "warn", "--log-level", "error", "run"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal ("error", result.Invocation.Options.RequestedLogLevel);
    }

    [Theory]
    [InlineData ("critical")]
    [InlineData ("none")]
    public void Parse_LogLevelCatalogAcceptsCriticalAndNone (string level)
    {
        CliParseResult result = _parser.Parse (["--log-level", level, "run"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (level, result.Invocation.Options.RequestedLogLevel);
    }

    [Theory]
    [InlineData ("trace", LogLevel.Trace)]
    [InlineData ("debug", LogLevel.Debug)]
    [InlineData ("info", LogLevel.Information)]
    [InlineData ("information", LogLevel.Information)]
    [InlineData ("warn", LogLevel.Warning)]
    [InlineData ("warning", LogLevel.Warning)]
    [InlineData ("error", LogLevel.Error)]
    [InlineData ("critical", LogLevel.Critical)]
    [InlineData ("none", LogLevel.None)]
    public void Parse_AllResolverLogLevelsAreAccepted (string level, LogLevel expected)
    {
        CliParseResult parseResult = _parser.Parse (["--log-level", level, "run"]);
        Assert.True (parseResult.IsSuccess);
        Assert.NotNull (parseResult.Invocation);

        CliSettings settings = CliSettingsResolver.Resolve (
            parseResult.Invocation.Options,
            new ConfigurationBuilder ().Build (),
            outputRedirected: false);

        Assert.Equal (expected, settings.LogLevel);
    }

    [Fact]
    public void Parse_RepeatedConfig_LastValueWins ()
    {
        CliParseResult result = _parser.Parse (["--config", "first.json", "--config", "second.json"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal ("second.json", result.Invocation.Options.ConfigPath);
        Assert.False (result.Invocation.Options.NoConfig);
    }

    [Fact]
    public void Parse_ConfigThenNoConfig_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["--config", "first.json", "--no-config"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.True (result.Invocation.Options.NoConfig);
        Assert.Null (result.Invocation.Options.ConfigPath);
    }

    [Fact]
    public void Parse_NoConfigThenConfig_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["--no-config", "--config", "second.json"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.False (result.Invocation.Options.NoConfig);
        Assert.Equal ("second.json", result.Invocation.Options.ConfigPath);
    }

    [Fact]
    public void Parse_VerboseThenQuiet_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["-v", "-q", "run"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal ("error", result.Invocation.Options.RequestedLogLevel);
    }

    [Fact]
    public void Parse_QuietThenVerbose_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["-q", "-v", "run"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal ("debug", result.Invocation.Options.RequestedLogLevel);
    }

    [Fact]
    public void Parse_NonInteractiveOption_IsRecognized ()
    {
        CliParseResult result = _parser.Parse (["--non-interactive"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Interactive, result.Invocation.Action);
        Assert.True (result.Invocation.Options.NonInteractive);
    }

    [Fact]
    public void Parse_JsonBeforeHelp_ReturnsHelpWithJson ()
    {
        CliParseResult result = _parser.Parse (["--json", "help"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Help, result.Invocation.Action);
        Assert.True (result.Invocation.Options.Json);
    }

    [Fact]
    public void Parse_HelpAfterCommand_IsUsageError ()
    {
        CliParseResult result = _parser.Parse (["run", "--help"]);

        Assert.False (result.IsSuccess);
        Assert.NotNull (result.Error);
    }

    [Fact]
    public void Parse_NoArguments_ReturnsInteractive ()
    {
        CliParseResult result = _parser.Parse ([]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Interactive, result.Invocation.Action);
        Assert.Null (result.Invocation.CommandName);
        Assert.Empty (result.Invocation.Arguments);
    }

    [Fact]
    public void Parse_ChatWithOption_ReturnsInteractive ()
    {
        CliParseResult result = _parser.Parse (["chat", "--no-color"]);

        Assert.True (result.IsSuccess);
        Assert.NotNull (result.Invocation);
        Assert.Equal (CliAction.Interactive, result.Invocation.Action);
        Assert.True (result.Invocation.Options.NoColor);
    }

    [Fact]
    public void Parse_ChatWithArgument_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["chat", "extra"]);

        Assert.False (result.IsSuccess);
        Assert.NotNull (result.Error);
    }
}
