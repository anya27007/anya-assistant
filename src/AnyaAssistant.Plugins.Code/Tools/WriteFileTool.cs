using System.Text;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class WriteFileTool : CodeToolBase, IPreparedConfirmation
{
    private const int MaxContentCharacters = 1_000_000;
    private const int MaxPreviewBytes = 128 * 1024;

    public WriteFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.WriteFile;
    public override string Description => "Creates or updates a UTF-8 text file inside the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative file path."},"content":{"type":"string"},"overwrite":{"type":"boolean","default":false}},"required":["path","content"],"additionalProperties":false}""";

    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        using var document = ParseArguments(arguments);
        var relative = GetString(document.RootElement, "path");
        var content = GetString(document.RootElement, "content");
        var overwrite = GetBoolean(document.RootElement, "overwrite");

        if (content.Length > MaxContentCharacters)
            throw new ArgumentException("Превышен предел в миллион символов.");
        if (content.Contains('\0'))
            throw new IOException("Ожидается текст UTF-8.");

        var path = ResolvePath(relative);
        var before = ReadExisting(path);

        if (before is not null && !overwrite)
            throw new IOException("Файл уже существует. Для замены задайте overwrite=true.");

        var prompt = $"{(before is null ? "Создать" : "Изменить")} {path}?\n{TextDiff.Create(before, content)}";

        return new PreparedConfirmationAction(prompt, async token =>
        {
            var current = ReadExisting(path);
            if (!string.Equals(current, before, StringComparison.Ordinal))
                throw new IOException("Файл изменился. Запросите новую правку.");

            await WriteAtomicAsync(path, content, overwrite: before is not null, token);

            return ToJson(new
            {
                success = true,
                path = Path.GetRelativePath(Path.GetDirectoryName(path)!, path).Replace('\\', '/'),
                charactersWritten = content.Length
            });
        });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        => PrepareAction(arguments).ExecuteAsync(cancellationToken);

    private string? ReadExisting(string path)
    {
        if (!File.Exists(path))
            return null;

        using var lease = PinDirectory(Path.GetDirectoryName(path)!);
        using var stream = OpenVerified(path);
        if (stream.Length > MaxPreviewBytes)
            throw new IOException("Для просмотра изменений выберите файл до 128 КиБ.");

        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false);
        var value = reader.ReadToEnd();
        if (value.Contains('\0'))
            throw new IOException("Ожидается текст UTF-8.");

        return value;
    }
}
