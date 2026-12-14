using System.Text;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Code.Tools;

/// <summary>Точечная замена текста в существующем файле с подтверждением и diff.</summary>
public sealed class EditFileTool : CodeToolBase, IPreparedConfirmation
{
    private const long MaxFileBytes = 1_048_576;

    public EditFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.EditFile;
    public override string Description => "Replaces exact text in a UTF-8 file inside the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative file path."},"oldText":{"type":"string","minLength":1,"description":"Exact text to replace."},"newText":{"type":"string","description":"Replacement text."},"replaceAll":{"type":"boolean","default":false}},"required":["path","oldText","newText"],"additionalProperties":false}""";

    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        using var document = ParseArguments(arguments);
        var relative = GetString(document.RootElement, "path");
        var oldText = GetString(document.RootElement, "oldText");
        var newText = GetString(document.RootElement, "newText");
        var replaceAll = GetBoolean(document.RootElement, "replaceAll");

        if (oldText.Length == 0)
            throw new ArgumentException("Текст для замены не может быть пустым.");
        if (oldText.Contains('\0') || newText.Contains('\0'))
            throw new ArgumentException("Ожидается текст UTF-8.");

        var path = ResolvePath(relative);
        var before = ReadText(path);
        var matches = CountOccurrences(before, oldText);

        if (matches == 0)
            throw new IOException("Текст для замены не найден.");
        if (matches > 1 && !replaceAll)
            throw new IOException("Найдено несколько совпадений. Уточните текст или задайте replaceAll=true.");

        var replacements = replaceAll ? matches : 1;
        var after = replaceAll
            ? before.Replace(oldText, newText, StringComparison.Ordinal)
            : ReplaceFirst(before, oldText, newText);

        var prompt = $"Изменить {path}? Замен: {replacements}.\n{TextDiff.Create(before, after)}";

        return new PreparedConfirmationAction(prompt, async token =>
        {
            var current = ReadText(path);
            if (!string.Equals(current, before, StringComparison.Ordinal))
                throw new IOException("Файл изменился. Запросите новую правку.");

            await WriteAtomicAsync(path, after, overwrite: true, token);

            return ToJson(new
            {
                path = Path.GetRelativePath(WorkspaceRoot, path).Replace('\\', '/'),
                replacements
            });
        });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        => PrepareAction(arguments).ExecuteAsync(cancellationToken);

    private string ReadText(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден.");

        using var lease = PinDirectory(Path.GetDirectoryName(path)!);
        using var stream = OpenVerified(path);
        if (stream.Length > MaxFileBytes)
            throw new InvalidOperationException("Файл превышает ограничение в 1 МиБ.");

        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false);
        var value = reader.ReadToEnd();
        if (value.Contains('\0'))
            throw new IOException("Ожидается текст UTF-8.");

        return value;
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;

        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private static string ReplaceFirst(string text, string oldText, string newText)
    {
        var index = text.IndexOf(oldText, StringComparison.Ordinal);
        return string.Concat(text.AsSpan(0, index), newText, text.AsSpan(index + oldText.Length));
    }
}
