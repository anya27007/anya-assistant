using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class CodeToolsTests : IDisposable
{
    private string _workspace = null!;

    public CodeToolsTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaCodeToolsTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
    }

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    [Fact]
    public void Constructor_MissingWorkspace_ThrowsAndDoesNotCreateFolder()
    {
        var missing = Path.Combine(_workspace, "not-created");

        Assert.ThrowsAny<DirectoryNotFoundException>(() =>
        {
            _ = new ReadFileTool(missing);
        });

        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public async Task WriteFile_CreatesFileInsideWorkspace()
    {
        var tool = new WriteFileTool(_workspace);

        await tool.ExecuteAsync("""{"path":"src/Example.cs","content":"class Example {}"}""");

        Assert.Equal("class Example {}", await File.ReadAllTextAsync(Path.Combine(_workspace, "src", "Example.cs")));
    }

    [Fact]
    public async Task WriteFile_DoesNotOverwriteWithoutExplicitFlag()
    {
        var file = Path.Combine(_workspace, "existing.txt");
        await File.WriteAllTextAsync(file, "original");
        var tool = new WriteFileTool(_workspace);

        await Assert.ThrowsAnyAsync<IOException>(
            () => tool.ExecuteAsync("""{"path":"existing.txt","content":"changed"}"""));

        Assert.Equal("original", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task ReadFile_ReturnsFileContent()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");
        var tool = new ReadFileTool(_workspace);

        var result = await tool.ExecuteAsync("""{"path":"sample.txt"}""");

        Assert.Contains("hello", result);
    }

    [Fact]
    public async Task ReadFile_RejectsPathOutsideWorkspace()
    {
        var tool = new ReadFileTool(_workspace);

        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
            () => tool.ExecuteAsync("""{"path":"../outside.txt"}"""));
    }

    [Fact]
    public async Task ListFiles_ListsWorkspaceEntries()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");
        var tool = new ListFilesTool(_workspace);

        var result = await tool.ExecuteAsync("""{"path":""}""");

        Assert.Contains("sample.txt", result);
    }

    [Fact]
    public async Task SearchFiles_FindsTextInSupportedFiles()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.cs"), "public class Needle {}");
        var tool = new SearchFilesTool(_workspace);

        var result = await tool.ExecuteAsync("""{"query":"Needle"}""");

        Assert.Contains("sample.cs", result);
        Assert.Contains("Needle", result);
    }
}
