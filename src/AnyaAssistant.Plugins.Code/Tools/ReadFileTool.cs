using System.Text;
using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class ReadFileTool : CodeToolBase
{
    private const long MaxFileBytes = 1_048_576;
    private const int DefaultLimit = 20_000;
    private const int MaxLimit = 200_000;
    private const int BufferSize = 8 * 1024;

    public ReadFileTool(string workspaceRoot) : base(workspaceRoot) { }

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.ReadFile;
    public override string Description => "Reads a UTF-8 text file from the configured project workspace.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","description":"Workspace-relative file path."},"offset":{"type":"integer","minimum":0,"default":0,"description":"Zero-based character offset."},"limit":{"type":"integer","minimum":1,"maximum":200000,"default":20000,"description":"Maximum characters to return."}},"required":["path"],"additionalProperties":false}""";

    public override async Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        using var document = ParseArguments(arguments);
        var path = ResolvePath(GetString(document.RootElement, "path"));

        var offset = GetInt32(document.RootElement, "offset", 0);
        var limit = GetInt32(document.RootElement, "limit", DefaultLimit);

        if (offset < 0)
            throw new ArgumentException("offset не может быть отрицательным.");
        if (limit is < 1 or > MaxLimit)
            throw new ArgumentException($"limit должен быть от 1 до {MaxLimit}.");

        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден.");

        using var lease = PinDirectory(Path.GetDirectoryName(path)!);
        using var info = OpenVerified(path);
        if (info.Length > MaxFileBytes)
            throw new InvalidOperationException("Файл превышает ограничение в 1 МиБ.");

        // Читаем потоково: храним только запрошенный фрагмент, остальное лишь подсчитываем.
        using var reader = new StreamReader(info);
        var buffer = new char[BufferSize];
        var selected = new StringBuilder(Math.Min(limit + 1, BufferSize));
        var total = 0;
        var start = offset == 0 ? 0 : -1;
        var closed = false;
        char? previous = null;
        char? pendingHigh = null;

        void Process(char character)
        {
            var index = total;

            if (start < 0 && index == offset)
            {
                var splitsPair = index > 0 &&
                    char.IsLowSurrogate(character) &&
                    previous is { } previousChar &&
                    char.IsHighSurrogate(previousChar);
                start = splitsPair ? offset + 1 : offset;
            }

            if (start >= 0 && !closed && index >= start)
            {
                if (index < start + limit)
                {
                    selected.Append(character);
                }
                else if (index == start + limit)
                {
                    if (selected.Length > 0 &&
                        char.IsHighSurrogate(selected[^1]) &&
                        char.IsLowSurrogate(character))
                        selected.Append(character);

                    closed = true;
                }
            }

            previous = character;
            total++;
        }

        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0)
            {
                if (pendingHigh is { } tail)
                    Process(tail);
                break;
            }

            var index = 0;
            if (pendingHigh is { } carried)
            {
                Process(carried);
                pendingHigh = null;
            }

            while (index < read)
            {
                var character = buffer[index++];
                if (index == read && char.IsHighSurrogate(character))
                {
                    // Старший суррогат в конце блока обработаем вместе со следующим символом.
                    pendingHigh = character;
                    break;
                }

                Process(character);
            }
        }

        if (offset > total)
            throw new ArgumentOutOfRangeException(nameof(arguments), "offset превышает длину файла.");

        if (start < 0)
            start = total;

        var content = selected.ToString();
        var nextOffset = start + content.Length;
        return ToJson(new
        {
            path = Path.GetFileName(path),
            content,
            offset = start,
            nextOffset,
            truncated = nextOffset < total,
            totalCharacters = total
        });
    }
}
