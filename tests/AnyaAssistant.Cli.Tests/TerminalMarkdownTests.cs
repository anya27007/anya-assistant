// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using Xunit;

namespace AnyaAssistant.Cli.Tests;

public sealed class TerminalMarkdownTests
{
    [Fact]
    public void PlainMarkdownRendersReadableStructureWithoutAnsi()
    {
        const string markdown = """
            # Заголовок

            **жирный** и *курсив*, `код` и ~~старое~~.

            - первый
            - второй

            1. один
            2. два

            > цитата

            ```csharp
            var x = 1;
            ```

            [ссылка](https://example.com)
            """;

        string text = TerminalMarkdown.Render(markdown, useAnsi: false);

        Assert.Contains("Заголовок", text);
        Assert.Contains("жирный", text);
        Assert.Contains("курсив", text);
        Assert.Contains("код", text);
        Assert.Contains("старое", text);
        Assert.Contains("• первый", text);
        Assert.Contains("1. один", text);
        Assert.Contains("│ цитата", text);
        Assert.Contains("  var x = 1;", text);
        Assert.Contains("ссылка (https://example.com)", text);
        Assert.DoesNotContain("**", text);
        Assert.DoesNotContain("```", text);
        Assert.DoesNotContain("\u001b[", text);
    }

    [Fact]
    public void AnsiMarkdownUsesColorsAndStripsControlCharacters()
    {
        string text = TerminalMarkdown.Render("# Привет\u001b[31m\n**важно**", useAnsi: true);

        Assert.Contains("\u001b[", text);
        Assert.Contains("важно", text);
        Assert.DoesNotContain("\u001b[31m", text);
    }

    [Fact]
    public void TableIsRenderedAsAlignedGrid()
    {
        const string markdown = """
            | x | 1 | 2 |
            |---|---|---|
            | 1 | 1 | 2 |
            | 2 | 2 | 4 |
            """;

        string text = TerminalMarkdown.Render(markdown, useAnsi: false);

        Assert.Contains("│ x │ 1 │ 2 │", text);
        Assert.Contains("│ 2 │ 2 │ 4 │", text);
        Assert.Contains("┌", text);
        Assert.Contains("┼", text);
        Assert.DoesNotContain("|---|", text);
    }

    [Fact]
    public void UnsafeLinkIsRenderedAsTextOnly()
    {
        string text = TerminalMarkdown.Render("[клик](javascript:alert(1))", useAnsi: false);

        Assert.Contains("клик", text);
        Assert.DoesNotContain("javascript", text);
    }
}
