using AnyaAssistant.Plugins.Code.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Plugins.Tests;

[TestClass]
public sealed class CodeToolsTests
{
    private string _workspace = null!;

    [TestInitialize]
    public void Initialize()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaCodeToolsTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    [TestMethod]
    public void Constructor_MissingWorkspace_ThrowsAndDoesNotCreateFolder()
    {
        var missing = Path.Combine(_workspace, "not-created");

        try
        {
            _ = new ReadFileTool(missing);
            Assert.Fail("Expected DirectoryNotFoundException.");
        }
        catch (DirectoryNotFoundException) { }

        Assert.IsFalse(Directory.Exists(missing));
    }

    [TestMethod]
    public async Task WriteFile_CreatesFileInsideWorkspace()
    {
        var tool = new WriteFileTool(_workspace);

        await tool.ExecuteAsync("""{"path":"src/Example.cs","content":"class Example {}"}""");

        Assert.AreEqual("class Example {}", await File.ReadAllTextAsync(Path.Combine(_workspace, "src", "Example.cs")));
    }

    [TestMethod]
    public async Task WriteFile_DoesNotOverwriteWithoutExplicitFlag()
    {
        var file = Path.Combine(_workspace, "existing.txt");
        await File.WriteAllTextAsync(file, "original");
        var tool = new WriteFileTool(_workspace);

        try
        {
            await tool.ExecuteAsync("""{"path":"existing.txt","content":"changed"}""");
            Assert.Fail("Expected IOException was not thrown.");
        }
        catch (IOException)
        {
        }

        Assert.AreEqual("original", await File.ReadAllTextAsync(file));
    }

    [TestMethod]
    public async Task ReadFile_ReturnsFileContent()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");
        var tool = new ReadFileTool(_workspace);

        var result = await tool.ExecuteAsync("""{"path":"sample.txt"}""");

        StringAssert.Contains(result, "hello");
    }

    [TestMethod]
    public async Task ReadFile_RejectsPathOutsideWorkspace()
    {
        var tool = new ReadFileTool(_workspace);

        try
        {
            await tool.ExecuteAsync("""{"path":"../outside.txt"}""");
            Assert.Fail("Expected UnauthorizedAccessException was not thrown.");
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [TestMethod]
    public async Task ListFiles_ListsWorkspaceEntries()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");
        var tool = new ListFilesTool(_workspace);

        var result = await tool.ExecuteAsync("""{"path":""}""");

        StringAssert.Contains(result, "sample.txt");
    }

    [TestMethod]
    public async Task SearchFiles_FindsTextInSupportedFiles()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.cs"), "public class Needle {}");
        var tool = new SearchFilesTool(_workspace);

        var result = await tool.ExecuteAsync("""{"query":"Needle"}""");

        StringAssert.Contains(result, "sample.cs");
        StringAssert.Contains(result, "Needle");
    }
}
