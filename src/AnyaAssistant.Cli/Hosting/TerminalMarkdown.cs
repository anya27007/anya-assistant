// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>Безопасное оформление Markdown для обычного терминала (StudioConsole и one-shot ask).</summary>
internal static class TerminalMarkdown
{
    private const string Pink = "38;2;255;148;188";
    private const string Cyan = "36";
    private const string Gray = "90";

    public static string Render(string? markdown, bool useAnsi = true)
    {
        string source = TerminalText.Sanitize(markdown).Replace("\r\n", "\n").Replace('\r', '\n');
        if (source.Length == 0) return string.Empty;
        string[] lines = source.Split('\n');
        var output = new StringBuilder(source.Length + 32);
        int index = 0;
        while (index < lines.Length)
        {
            string line = lines[index];
            string trimmed = line.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                index++;
                while (index < lines.Length && !lines[index].TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    string code = "  " + lines[index];
                    output.AppendLine(useAnsi ? Ansi(Cyan, code) : code);
                    index++;
                }
                if (index < lines.Length) index++;
                continue;
            }

            if (trimmed.Length == 0)
            {
                output.AppendLine();
                index++;
                continue;
            }

            int heading = HeadingLevel(line);
            if (heading > 0)
            {
                string text = line.TrimStart()[heading..].Trim();
                string rendered = Inline(text, useAnsi);
                output.AppendLine(useAnsi ? Ansi("1;" + Pink, rendered) : rendered);
                index++;
                continue;
            }

            if (IsHorizontalRule(trimmed))
            {
                output.AppendLine(useAnsi ? Ansi(Gray, "────────────────────────") : "────────────────────────");
                index++;
                continue;
            }

            if (trimmed.StartsWith('>'))
            {
                while (index < lines.Length && lines[index].TrimStart().StartsWith('>'))
                {
                    string quote = lines[index].TrimStart()[1..].TrimStart();
                    string rendered = Inline(quote, useAnsi);
                    output.AppendLine(useAnsi ? Ansi(Gray, "│ ") + rendered : "│ " + rendered);
                    index++;
                }
                continue;
            }

            if (IsTableStart(lines, index))
            {
                AppendTable(lines, ref index, output, useAnsi);
                continue;
            }

            if (IsUnorderedList(line, out string item))
            {
                string rendered = "• " + Inline(item, useAnsi);
                output.AppendLine(rendered);
                index++;
                continue;
            }

            if (IsOrderedList(line, out string number, out string orderedItem))
            {
                output.AppendLine(number + " " + Inline(orderedItem, useAnsi));
                index++;
                continue;
            }

            var paragraph = new StringBuilder();
            while (index < lines.Length)
            {
                string current = lines[index];
                if (current.Trim().Length == 0 ||
                    current.TrimStart().StartsWith("```", StringComparison.Ordinal) ||
                    HeadingLevel(current) > 0 ||
                    IsHorizontalRule(current.Trim()) ||
                    current.TrimStart().StartsWith('>') ||
                    IsUnorderedList(current, out _) ||
                    IsOrderedList(current, out _, out _) ||
                    IsTableStart(lines, index))
                    break;
                if (paragraph.Length > 0) paragraph.Append('\n');
                paragraph.Append(Inline(current.Trim(), useAnsi));
                index++;
            }
            if (paragraph.Length == 0)
            {
                output.AppendLine(Inline(line, useAnsi));
                index++;
            }
            else
            {
                output.AppendLine(paragraph.ToString());
            }
        }
        return output.ToString().TrimEnd('\n');
    }

    private static string Inline(string text, bool useAnsi)
    {
        var output = new StringBuilder(text.Length);
        int index = 0;
        while (index < text.Length)
        {
            char current = text[index];
            if (current == '\\' && index + 1 < text.Length && "*_`~[]()#".Contains(text[index + 1]))
            {
                output.Append(text[index + 1]);
                index += 2;
                continue;
            }

            if (current == '`')
            {
                int end = text.IndexOf('`', index + 1);
                if (end > index)
                {
                    string code = text[(index + 1)..end];
                    output.Append(useAnsi ? Ansi(Cyan, code) : code);
                    index = end + 1;
                    continue;
                }
            }

            if ((current == '*' || current == '_') && index + 1 < text.Length && text[index + 1] == current)
            {
                string marker = new string(current, 2);
                int end = text.IndexOf(marker, index + 2, StringComparison.Ordinal);
                if (end > index + 1)
                {
                    string inner = Inline(text[(index + 2)..end], useAnsi);
                    output.Append(useAnsi ? Ansi("1", inner) : inner);
                    index = end + 2;
                    continue;
                }
            }

            if (current == '~' && index + 1 < text.Length && text[index + 1] == '~')
            {
                int end = text.IndexOf("~~", index + 2, StringComparison.Ordinal);
                if (end > index + 1)
                {
                    string inner = Inline(text[(index + 2)..end], useAnsi);
                    output.Append(useAnsi ? Ansi("9", inner) : inner);
                    index = end + 2;
                    continue;
                }
            }

            if (current == '*' || current == '_')
            {
                int end = text.IndexOf(current, index + 1);
                if (end > index + 1)
                {
                    string inner = Inline(text[(index + 1)..end], useAnsi);
                    output.Append(useAnsi ? Ansi("3", inner) : inner);
                    index = end + 1;
                    continue;
                }
            }

            if (current == '[')
            {
                int labelEnd = text.IndexOf("](", index + 1, StringComparison.Ordinal);
                int urlEnd = labelEnd > 0 ? text.IndexOf(')', labelEnd + 2) : -1;
                if (labelEnd > 0 && urlEnd > labelEnd + 2)
                {
                    string label = text[(index + 1)..labelEnd];
                    string url = text[(labelEnd + 2)..urlEnd];
                    if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                        url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    {
                        string renderedLabel = Inline(label, useAnsi);
                        string suffix = label.Equals(url, StringComparison.Ordinal) ? "" : $" ({url})";
                        output.Append(useAnsi ? Ansi("4;" + Cyan, renderedLabel) + suffix : renderedLabel + suffix);
                    }
                    else
                    {
                        output.Append(label);
                    }
                    index = urlEnd + 1;
                    continue;
                }
            }

            output.Append(current);
            index++;
        }
        return output.ToString();
    }

    private static int HeadingLevel(string line)
    {
        int count = 0;
        while (count < line.Length && count < 6 && line[count] == '#') count++;
        return count > 0 && count < line.Length && line[count] == ' ' ? count : 0;
    }

    private static bool IsHorizontalRule(string trimmed)
    {
        if (trimmed.Length < 3) return false;
        char marker = trimmed[0];
        if (marker is not ('-' or '*' or '_')) return false;
        int count = 0;
        foreach (char character in trimmed)
        {
            if (character == marker) count++;
            else if (character != ' ') return false;
        }
        return count >= 3;
    }

    private static void AppendTable(
        string[] lines, ref int index, StringBuilder output, bool useAnsi)
    {
        string[] headers = SplitTableRow(lines[index]);
        index += 2;
        var rows = new List<string[]>();
        while (index < lines.Length && lines[index].Trim().Length > 0 &&
               lines[index].Contains('|') && !IsTableSeparator(lines[index]))
        {
            string[] row = SplitTableRow(lines[index]);
            if (row.Length == 0) break;
            rows.Add(row);
            index++;
        }

        int columns = headers.Length;
        var widths = new int[columns];
        for (int col = 0; col < columns; col++)
            widths[col] = DisplayPlain(headers[col]).Length;
        foreach (string[] row in rows)
            for (int col = 0; col < Math.Min(columns, row.Length); col++)
                widths[col] = Math.Max(widths[col], DisplayPlain(row[col]).Length);

        var headerLine = new StringBuilder();
        headerLine.Append('┌');
        for (int col = 0; col < columns; col++)
        {
            if (col > 0) headerLine.Append('┬');
            headerLine.Append(new string('─', widths[col] + 2));
        }
        headerLine.Append('┐');
        output.AppendLine(useAnsi ? Ansi(Gray, headerLine.ToString()) : headerLine.ToString());

        output.AppendLine(FormatTableRow(headers, widths, columns, useAnsi, header: true));
        output.AppendLine(useAnsi
            ? Ansi(Gray, FormatTableSeparator(widths))
            : FormatTableSeparator(widths));
        foreach (string[] row in rows)
            output.AppendLine(FormatTableRow(row, widths, columns, useAnsi, header: false));
    }

    private static string FormatTableRow(
        string[] cells, int[] widths, int columns, bool useAnsi, bool header)
    {
        var line = new StringBuilder();
        line.Append('│');
        for (int col = 0; col < columns; col++)
        {
            string plain = DisplayPlain(col < cells.Length ? cells[col] : string.Empty);
            string rendered = Inline(col < cells.Length ? cells[col] : string.Empty, useAnsi);
            string padded = " " + rendered + new string(' ', Math.Max(0, widths[col] - plain.Length) + 1);
            if (header && useAnsi) padded = Ansi("1;" + Pink, padded);
            line.Append(padded).Append('│');
        }
        return line.ToString();
    }

    private static string FormatTableSeparator(int[] widths)
    {
        var line = new StringBuilder();
        line.Append('├');
        for (int col = 0; col < widths.Length; col++)
        {
            if (col > 0) line.Append('┼');
            line.Append(new string('─', widths[col] + 2));
        }
        line.Append('┤');
        return line.ToString();
    }

    private static string DisplayPlain(string cell)
    {
        string rendered = Inline(cell, false);
        return TerminalText.Sanitize(rendered);
    }

    private static bool IsTableStart(string[] lines, int index)
    {
        if (index + 1 >= lines.Length) return false;
        string[] headers = SplitTableRow(lines[index]);
        return headers.Length >= 2 && IsTableSeparator(lines[index + 1]);
    }

    private static bool IsTableSeparator(string line)
    {
        string[] cells = SplitTableRow(line);
        if (cells.Length == 0) return false;
        foreach (string cell in cells)
        {
            if (cell.Length < 2 || cell.Contains(' ') || !cell.All(character => character is '-' or ':'))
                return false;
            if (!cell.Contains('-')) return false;
        }
        return true;
    }

    private static string[] SplitTableRow(string line)
    {
        string trimmed = line.Trim();
        if (!trimmed.Contains('|')) return [];
        string inner = trimmed;
        if (inner.StartsWith('|')) inner = inner[1..];
        if (inner.EndsWith('|')) inner = inner[..^1];
        string[] cells = inner.Split('|');
        for (int i = 0; i < cells.Length; i++) cells[i] = cells[i].Trim();
        return cells.Length >= 2 ? cells : [];
    }

    private static bool IsUnorderedList(string line, out string item)
    {
        string trimmed = line.TrimStart();
        if (trimmed.Length >= 2 && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ')
        {
            item = trimmed[2..].Trim();
            return true;
        }
        item = string.Empty;
        return false;
    }

    private static bool IsOrderedList(string line, out string number, out string item)
    {
        string trimmed = line.TrimStart();
        int digits = 0;
        while (digits < trimmed.Length && char.IsDigit(trimmed[digits])) digits++;
        if (digits > 0 && digits + 1 < trimmed.Length && trimmed[digits] is '.' or ')' && trimmed[digits + 1] == ' ')
        {
            number = trimmed[..(digits + 1)];
            item = trimmed[(digits + 2)..].Trim();
            return true;
        }
        number = string.Empty;
        item = string.Empty;
        return false;
    }

    private static string Ansi(string style, string text) => $"\u001b[{style}m{text}\u001b[0m";
}
