// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;

namespace AnyaAssistant.Cli.Tests.Hosting;
public sealed class TerminalTextTests
{
    [Fact]
    public void Sanitize_RemovesControlCharactersExceptNewlineAndTab ()
    {
        string value = "строка\u001b[31m красная\u0007\u0000\nвторая\tколонка\r";

        string result = TerminalText.Sanitize (value);

        Assert.Equal ("строка[31m красная\nвторая\tколонка", result);
    }

    [Fact]
    public void Sanitize_NullOrEmpty_ReturnsEmpty ()
    {
        Assert.Equal (string.Empty, TerminalText.Sanitize (null));
        Assert.Equal (string.Empty, TerminalText.Sanitize (string.Empty));
    }
}
