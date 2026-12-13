using System.Text;
using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Plugins.Code.Tools;

namespace AnyaAssistant.Studio;

public sealed class ReviewedWriter(string root) : CodeToolBase(root), IPreparedConfirmation
{
    private readonly WriteFileTool _writer = new(root);
    private readonly Stack<(string Path, string? Before, string After)> _undo = new();
    public override string Name => _writer.Name;
    public override string Description => _writer.Description;
    public override string ParametersJsonSchema => _writer.ParametersJsonSchema;
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public string? UndoPath => _undo.TryPeek(out var edit) ? edit.Path : null;

    private string? Read(string relative)
    {
        var path = ResolvePath(relative);
        if (!File.Exists(path)) return null;
        using var lease = PinDirectory(Path.GetDirectoryName(path)!);
        using var stream = OpenVerified(path);
        if (stream.Length > 128 * 1024) throw new IOException("Для просмотра изменений выберите файл до 128 КиБ.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false);
        var value = reader.ReadToEnd();
        if (value.Contains('\0')) throw new IOException("Ожидается текст UTF-8.");
        return value;
    }

    private static string Diff(string? oldText, string newText)
    {
        string[] a = oldText?.Split('\n') ?? [];
        string[] b = newText.Split('\n');
        int first = 0, end = 0;
        while (first < Math.Min(a.Length, b.Length) && a[first] == b[first]) first++;
        while (end < Math.Min(a.Length, b.Length) - first && a[^(end + 1)] == b[^(end + 1)]) end++;
        return $"@@ строка {first + 1} @@\n" + string.Join("\n",
            a[first..^end].Select(x => "− " + x).Concat(b[first..^end].Select(x => "+ " + x)));
    }

    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;
    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        using var doc = ParseArguments(arguments);
        var relative = GetString(doc.RootElement, "path");
        var after = GetString(doc.RootElement, "content");
        if (!doc.RootElement.TryGetProperty("content", out _) || Encoding.UTF8.GetByteCount(after) > 131072 ||
            after.Contains('\0') || _undo.Count >= 32)
            throw new IOException("Проверьте текст и лимиты записи (128 КиБ, 32 правки за сеанс).");
        var before = Read(relative);
        if (before != null && !GetBoolean(doc.RootElement, "overwrite"))
            throw new IOException("Файл уже существует. Требуется overwrite=true.");
        var prompt = $"{(before == null ? "Создать" : "Изменить")} {ResolvePath(relative)}?\n{Diff(before, after)}";
        return new(prompt, async token =>
        {
            if (Read(relative) != before) throw new IOException("Файл изменился. Запросите новую правку.");
            var result = await _writer.ExecuteAsync(JsonSerializer.Serialize(new
                { path = relative, content = after, overwrite = before != null }), token);
            _undo.Push((relative, before, after));
            return result;
        });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        => PrepareAction(arguments).ExecuteAsync(cancellationToken);

    public async Task UndoAsync(CancellationToken token)
    {
        if (!_undo.TryPeek(out var edit)) throw new InvalidOperationException("Нет правок для отмены.");
        var target = ResolvePath(edit.Path);
        using var lease = PinDirectory(Path.GetDirectoryName(target)!);
        if (Read(edit.Path) != edit.After) throw new IOException("Файл уже менялся. Отмена остановлена.");
        token.ThrowIfCancellationRequested();
        if (edit.Before == null) File.Delete(target);
        else await _writer.ExecuteAsync(JsonSerializer.Serialize(new
            { path = edit.Path, content = edit.Before, overwrite = true }), token);
        _undo.Pop();
    }
}
