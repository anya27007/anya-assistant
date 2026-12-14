using System.Text.Json;
using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class CodeToolsWalkTests : IDisposable
{
    private string _workspace = null!;

    public CodeToolsWalkTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaCodeWalkTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
    }

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    private void CreateFile(string relative, string content = "x")
    {
        var path = Path.Combine(_workspace, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public async Task ListFiles_HonorsRootGitIgnoreRules()
    {
        CreateFile(".gitignore", """
            # комментарий

            *.log
            !important.log
            ignored-dir/
            sub/**/generated.cs
            temp?.txt
            """);
        CreateFile("root.log");
        CreateFile("important.log");
        CreateFile("keep.txt");
        CreateFile("ignored-dir/hidden.txt");
        CreateFile("sub/a/generated.cs");
        CreateFile("sub/a/keep.cs");
        CreateFile("temp1.txt");
        CreateFile("temp12.txt");

        var tool = new ListFilesTool(_workspace);
        var result = await tool.ExecuteAsync("""{"path":"","recursive":true}""");
        using var document = JsonDocument.Parse(result);
        var paths = document.RootElement.GetProperty("entries").EnumerateArray()
            .Select(entry => entry.GetProperty("path").GetString()!)
            .ToArray();

        Assert.Contains("important.log", paths);
        Assert.Contains("keep.txt", paths);
        Assert.Contains("sub/a/keep.cs", paths);
        Assert.Contains("temp12.txt", paths);
        Assert.DoesNotContain("root.log", paths);
        Assert.DoesNotContain("ignored-dir", paths);
        Assert.DoesNotContain("ignored-dir/hidden.txt", paths);
        Assert.DoesNotContain("sub/a/generated.cs", paths);
        Assert.DoesNotContain("temp1.txt", paths);
    }

    [Fact]
    public async Task ListFiles_HonorsGitIgnoreInTraversedDirectories()
    {
        CreateFile(".gitignore", "*.tmp");
        CreateFile("sub/.gitignore", "nested.txt\n!keep.tmp");
        CreateFile("sub/nested.txt");
        CreateFile("sub/ignored.tmp");
        CreateFile("sub/keep.tmp");
        CreateFile("sub/visible.txt");

        var tool = new ListFilesTool(_workspace);
        var result = await tool.ExecuteAsync("""{"path":"sub","recursive":true}""");
        using var document = JsonDocument.Parse(result);
        var paths = document.RootElement.GetProperty("entries").EnumerateArray()
            .Select(entry => entry.GetProperty("path").GetString()!)
            .ToArray();

        Assert.Contains("visible.txt", paths);
        Assert.Contains("keep.tmp", paths);
        Assert.DoesNotContain("nested.txt", paths);
        Assert.DoesNotContain("ignored.tmp", paths);
    }

    [Fact]
    public async Task ListFiles_SkipsDefaultDirectories()
    {
        CreateFile(".git/HEAD");
        CreateFile("bin/app.dll");
        CreateFile("obj/cache.txt");
        CreateFile("node_modules/pkg/index.js");
        CreateFile(".vs/state.txt");
        CreateFile("TestResults/report.trx");
        CreateFile("src/app.cs");

        var tool = new ListFilesTool(_workspace);
        var result = await tool.ExecuteAsync("""{"path":"","recursive":true}""");

        Assert.Contains("src/app.cs", result);
        foreach (var skipped in new[]
        {
            ".git", "bin", "obj", "node_modules", ".vs", "TestResults", "HEAD", "cache.txt"
        })
        {
            Assert.False(result.Contains(skipped, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ListFiles_TruncatedIsFalseAtExactly500Entries()
    {
        for (var index = 0; index < 500; index++)
            CreateFile($"file{index:D3}.txt");

        var tool = new ListFilesTool(_workspace);

        using (var exact = JsonDocument.Parse(await tool.ExecuteAsync("""{"path":""}""")))
        {
            Assert.Equal(500, exact.RootElement.GetProperty("entries").GetArrayLength());
            Assert.False(exact.RootElement.GetProperty("truncated").GetBoolean());
        }

        CreateFile("file500.txt");

        using (var over = JsonDocument.Parse(await tool.ExecuteAsync("""{"path":""}""")))
        {
            Assert.Equal(500, over.RootElement.GetProperty("entries").GetArrayLength());
            Assert.True(over.RootElement.GetProperty("truncated").GetBoolean());
        }
    }
}
