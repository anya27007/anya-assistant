// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Input;

namespace AnyaAssistant.Cli.Tests.Input;

[TestClass]
public sealed class CliArgumentParserTests
{
    private readonly CliArgumentParser _parser = new ();

    [TestMethod]
    public void Parse_OptionBeforeCommand_RemovesOptionFromCommandArguments ()
    {
        CliParseResult result = _parser.Parse (["--json", "run", "file.txt"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Command, result.Invocation.Action);
        Assert.AreEqual ("run", result.Invocation.CommandName);
        CollectionAssert.AreEqual (new[] { "file.txt" }, result.Invocation.Arguments.ToArray ());
        Assert.IsTrue (result.Invocation.Options.Json);
    }

    [TestMethod]
    public void Parse_OptionAfterCommand_RemovesOptionFromCommandArguments ()
    {
        CliParseResult result = _parser.Parse (["run", "file.txt", "--json"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Command, result.Invocation.Action);
        Assert.AreEqual ("run", result.Invocation.CommandName);
        CollectionAssert.AreEqual (new[] { "file.txt" }, result.Invocation.Arguments.ToArray ());
        Assert.IsTrue (result.Invocation.Options.Json);
    }

    [TestMethod]
    public void Parse_EndOfOptions_PassesEverythingAfterMarkerToCommand ()
    {
        CliParseResult result = _parser.Parse (["run", "--", "--json", "--no-color"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Command, result.Invocation.Action);
        Assert.AreEqual ("run", result.Invocation.CommandName);
        CollectionAssert.AreEqual (new[] { "--json", "--no-color" }, result.Invocation.Arguments.ToArray ());
        Assert.IsFalse (result.Invocation.Options.Json);
        Assert.IsFalse (result.Invocation.Options.NoColor);
    }

    [TestMethod]
    public void Parse_EndOfOptions_DoesNotDisableEarlierOptions ()
    {
        CliParseResult result = _parser.Parse (["--json", "--", "run", "--no-color"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual ("run", result.Invocation.CommandName);
        CollectionAssert.AreEqual (new[] { "--no-color" }, result.Invocation.Arguments.ToArray ());
        Assert.IsTrue (result.Invocation.Options.Json);
        Assert.IsFalse (result.Invocation.Options.NoColor);
    }

    [TestMethod]
    public void Parse_MissingValue_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["--config"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNull (result.Invocation);
        Assert.IsNotNull (result.Error);
        Assert.Contains ("--config", result.Error);
        Assert.Contains ("значение", result.Error);
    }

    [TestMethod]
    public void Parse_MissingValueAfterCommand_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["run", "--data-dir"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNotNull (result.Error);
        Assert.Contains ("--data-dir", result.Error);
    }

    [TestMethod]
    public void Parse_MissingValueBeforeJson_StillReportsJsonOption ()
    {
        CliParseResult result = _parser.Parse (["--config", "--json"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsTrue (result.Options.Json);
        Assert.IsNotNull (result.Error);
        Assert.Contains ("--config", result.Error);
    }

    [TestMethod]
    public void Parse_EmptyValue_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["--config", ""]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNotNull (result.Error);
        Assert.Contains ("--config", result.Error);
    }

    [TestMethod]
    public void Parse_ValueStartingWithDash_IsAccepted ()
    {
        CliParseResult result = _parser.Parse (["--config", "-custom.json", "run", "file.txt"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual ("-custom.json", result.Invocation.Options.ConfigPath);
        Assert.AreEqual ("run", result.Invocation.CommandName);
        CollectionAssert.AreEqual (new[] { "file.txt" }, result.Invocation.Arguments.ToArray ());
    }

    [TestMethod]
    public void Parse_UnknownOption_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["--unknown"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNull (result.Invocation);
        Assert.IsNotNull (result.Error);
        Assert.Contains ("--unknown", result.Error);
    }

    [TestMethod]
    public void Parse_UnknownOptionAfterCommand_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["run", "--force"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNotNull (result.Error);
        Assert.Contains ("--force", result.Error);
    }

    [TestMethod]
    public void Parse_RepeatedLogLevel_LastValueWins ()
    {
        CliParseResult result = _parser.Parse (["--log-level", "warn", "--log-level", "error", "run"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual ("error", result.Invocation.Options.RequestedLogLevel);
    }

    [TestMethod]
    public void Parse_RepeatedConfig_LastValueWins ()
    {
        CliParseResult result = _parser.Parse (["--config", "first.json", "--config", "second.json"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual ("second.json", result.Invocation.Options.ConfigPath);
        Assert.IsFalse (result.Invocation.Options.NoConfig);
    }

    [TestMethod]
    public void Parse_ConfigThenNoConfig_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["--config", "first.json", "--no-config"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.IsTrue (result.Invocation.Options.NoConfig);
        Assert.IsNull (result.Invocation.Options.ConfigPath);
    }

    [TestMethod]
    public void Parse_NoConfigThenConfig_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["--no-config", "--config", "second.json"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.IsFalse (result.Invocation.Options.NoConfig);
        Assert.AreEqual ("second.json", result.Invocation.Options.ConfigPath);
    }

    [TestMethod]
    public void Parse_VerboseThenQuiet_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["-v", "-q", "run"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual ("error", result.Invocation.Options.RequestedLogLevel);
    }

    [TestMethod]
    public void Parse_QuietThenVerbose_LastOptionWins ()
    {
        CliParseResult result = _parser.Parse (["-q", "-v", "run"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual ("debug", result.Invocation.Options.RequestedLogLevel);
    }

    [TestMethod]
    public void Parse_NonInteractiveOption_IsRecognized ()
    {
        CliParseResult result = _parser.Parse (["--non-interactive"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Interactive, result.Invocation.Action);
        Assert.IsTrue (result.Invocation.Options.NonInteractive);
    }

    [TestMethod]
    public void Parse_JsonBeforeHelp_ReturnsHelpWithJson ()
    {
        CliParseResult result = _parser.Parse (["--json", "help"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Help, result.Invocation.Action);
        Assert.IsTrue (result.Invocation.Options.Json);
    }

    [TestMethod]
    public void Parse_HelpAfterCommand_IsUsageError ()
    {
        CliParseResult result = _parser.Parse (["run", "--help"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNotNull (result.Error);
    }

    [TestMethod]
    public void Parse_NoArguments_ReturnsInteractive ()
    {
        CliParseResult result = _parser.Parse ([]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Interactive, result.Invocation.Action);
        Assert.IsNull (result.Invocation.CommandName);
        Assert.IsEmpty (result.Invocation.Arguments);
    }

    [TestMethod]
    public void Parse_ChatWithOption_ReturnsInteractive ()
    {
        CliParseResult result = _parser.Parse (["chat", "--no-color"]);

        Assert.IsTrue (result.IsSuccess);
        Assert.IsNotNull (result.Invocation);
        Assert.AreEqual (CliAction.Interactive, result.Invocation.Action);
        Assert.IsTrue (result.Invocation.Options.NoColor);
    }

    [TestMethod]
    public void Parse_ChatWithArgument_ReturnsUsageError ()
    {
        CliParseResult result = _parser.Parse (["chat", "extra"]);

        Assert.IsFalse (result.IsSuccess);
        Assert.IsNotNull (result.Error);
    }
}
