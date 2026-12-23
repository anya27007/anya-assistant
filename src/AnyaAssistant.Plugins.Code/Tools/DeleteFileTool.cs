// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.Code.Tools;

public sealed class DeleteFileTool(string workspaceRoot, IFileSystemService fileSystem)
    : CodeToolBase(workspaceRoot), IPreparedConfirmation
{
    private readonly IFileSystemService _fileSystem = fileSystem
        ?? throw new ArgumentNullException(nameof(fileSystem));

    public override string Name => ToolNames.DeleteFile;
    public override string Description => "Moves a file or directory inside the workspace to the OS trash.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema =>
        """{"type":"object","properties":{"path":{"type":"string","minLength":1,"description":"Workspace-relative file or directory path."}},"required":["path"],"additionalProperties":false}""";

    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        using var document = ParseArguments(arguments);
        string relative = GetString(document.RootElement, "path");
        string path = ResolvePath(relative);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (path.Equals(WorkspaceRoot, comparison))
            throw new ArgumentException("Нельзя удалить корень workspace.");
        bool isDirectory = Directory.Exists(path);
        if (!isDirectory && !File.Exists(path))
            throw new FileNotFoundException("Файл или каталог не найден.");
        string kind = isDirectory ? "каталог" : "файл";
        string display = Path.GetRelativePath(WorkspaceRoot, path).Replace('\\', '/');
        string prompt = $"Переместить {kind} «{display}» в корзину?";
        return new PreparedConfirmationAction(prompt, async token =>
        {
            await _fileSystem.MoveToTrashAsync(path, token);
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                path = display,
                trashed = true,
                kind
            });
        });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        => PrepareAction(arguments).ExecuteAsync(cancellationToken);
}
