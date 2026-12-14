using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class CodeToolsConfirmationTests : IDisposable
{
    private string _workspace = null!;

    public CodeToolsConfirmationTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaCodeConfirmationTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
    }

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    [Fact]
    public void WriteFile_IsDangerousAndImplementsPreparedConfirmation()
    {
        var tool = new WriteFileTool(_workspace);

        Assert.True(tool is IPreparedConfirmation);
        Assert.Equal(RiskLevel.Dangerous, tool.RiskLevel);
        Assert.Equal("code.write_file", tool.Name);
    }

    [Fact]
    public async Task WriteFile_PrepareShowsDiffAndDoesNotWriteUntilExecute()
    {
        var file = Path.Combine(_workspace, "sample.txt");
        await File.WriteAllTextAsync(file, "one\ntwo\n");
        var tool = new WriteFileTool(_workspace);

        var prepared = tool.PrepareAction(
            """{"path":"sample.txt","content":"one\nTWO\n","overwrite":true}""");

        Assert.Contains("Изменить", prepared.Prompt);
        Assert.Contains("@@ строка 2 @@", prepared.Prompt);
        Assert.Contains("− two", prepared.Prompt);
        Assert.Contains("+ TWO", prepared.Prompt);
        Assert.Equal("one\ntwo\n", await File.ReadAllTextAsync(file));

        await prepared.ExecuteAsync(CancellationToken.None);

        Assert.Equal("one\nTWO\n", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public void WriteFile_CreatePreviewUsesPlusLines()
    {
        var tool = new WriteFileTool(_workspace);

        var prepared = tool.PrepareAction("""{"path":"new.txt","content":"first\nsecond"}""");

        Assert.Contains("Создать", prepared.Prompt);
        Assert.Contains("@@ строка 1 @@", prepared.Prompt);
        Assert.Contains("+ first", prepared.Prompt);
        Assert.Contains("+ second", prepared.Prompt);
        Assert.False(File.Exists(Path.Combine(_workspace, "new.txt")));
    }

    [Fact]
    public async Task WriteFile_RequiresOverwriteForExistingFile()
    {
        var file = Path.Combine(_workspace, "existing.txt");
        await File.WriteAllTextAsync(file, "original");
        var tool = new WriteFileTool(_workspace);

        Assert.ThrowsAny<IOException>(() =>
        {
            _ = tool.PrepareAction("""{"path":"existing.txt","content":"changed"}""");
        });

        Assert.Equal("original", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task WriteFile_PreparedExecutionRejectsChangedFile()
    {
        var file = Path.Combine(_workspace, "race.txt");
        await File.WriteAllTextAsync(file, "before");
        var tool = new WriteFileTool(_workspace);
        var prepared = tool.PrepareAction(
            """{"path":"race.txt","content":"after","overwrite":true}""");

        await File.WriteAllTextAsync(file, "external");

        await Assert.ThrowsAnyAsync<IOException>(() => prepared.ExecuteAsync(CancellationToken.None));

        Assert.Equal("external", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task WriteFile_RejectsNulAndInvalidUtf8AndOversizedExistingFile()
    {
        var tool = new WriteFileTool(_workspace);

        Assert.ThrowsAny<IOException>(() =>
        {
            _ = tool.PrepareAction("""{"path":"nul.txt","content":"a\u0000b"}""");
        });

        var invalid = Path.Combine(_workspace, "invalid.txt");
        await File.WriteAllBytesAsync(invalid, [0xC3, 0x28, 0x41]);
        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => tool.ExecuteAsync("""{"path":"invalid.txt","content":"ok","overwrite":true}"""));
        Assert.Equal(3, (await File.ReadAllBytesAsync(invalid)).Length);

        var large = Path.Combine(_workspace, "large.txt");
        await File.WriteAllBytesAsync(large, new byte[(128 * 1024) + 1]);
        Assert.ThrowsAny<IOException>(() =>
        {
            _ = tool.PrepareAction("""{"path":"large.txt","content":"ok","overwrite":true}""");
        });
    }

    [Fact]
    public async Task WriteFile_AtomicCreationCreatesDirectoriesAndLeavesNoTempFiles()
    {
        var tool = new WriteFileTool(_workspace);

        await tool.ExecuteAsync("""{"path":"a/b/sample.txt","content":"text"}""");

        var directory = Path.Combine(_workspace, "a", "b");
        Assert.Equal(
            new[] { "sample.txt" },
            Directory.GetFiles(directory).Select(Path.GetFileName).ToArray());
        Assert.Equal("text", await File.ReadAllTextAsync(Path.Combine(directory, "sample.txt")));
    }

    [Fact]
    public void EditFile_IsDangerousWithExpectedName()
    {
        var tool = new EditFileTool(_workspace);

        Assert.True(tool is IPreparedConfirmation);
        Assert.Equal(RiskLevel.Dangerous, tool.RiskLevel);
        Assert.Equal("code.edit_file", tool.Name);
    }

    [Fact]
    public async Task EditFile_SingleReplacementReturnsDiffAndCount()
    {
        var file = Path.Combine(_workspace, "sample.txt");
        await File.WriteAllTextAsync(file, "alpha beta alpha");
        var tool = new EditFileTool(_workspace);

        var prepared = tool.PrepareAction(
            """{"path":"sample.txt","oldText":"beta","newText":"gamma"}""");

        Assert.Contains("@@ строка 1 @@", prepared.Prompt);
        Assert.Contains("− alpha beta alpha", prepared.Prompt);
        Assert.Contains("+ alpha gamma alpha", prepared.Prompt);
        Assert.Equal("alpha beta alpha", await File.ReadAllTextAsync(file));

        var result = await prepared.ExecuteAsync(CancellationToken.None);
        using var json = JsonDocument.Parse(result);
        Assert.Equal("sample.txt", json.RootElement.GetProperty("path").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("replacements").GetInt32());
        Assert.Equal("alpha gamma alpha", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task EditFile_MissingTextThrows()
    {
        var file = Path.Combine(_workspace, "sample.txt");
        await File.WriteAllTextAsync(file, "hello");
        var tool = new EditFileTool(_workspace);

        await Assert.ThrowsAnyAsync<IOException>(() => tool.ExecuteAsync(
            """{"path":"sample.txt","oldText":"absent","newText":"x"}"""));

        Assert.Equal("hello", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task EditFile_MultipleOccurrencesRequiresReplaceAll()
    {
        var file = Path.Combine(_workspace, "sample.txt");
        await File.WriteAllTextAsync(file, "x x x");
        var tool = new EditFileTool(_workspace);

        await Assert.ThrowsAnyAsync<IOException>(
            () => tool.ExecuteAsync("""{"path":"sample.txt","oldText":"x","newText":"y"}"""));

        Assert.Equal("x x x", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task EditFile_ReplaceAllReplacesEveryOccurrence()
    {
        var file = Path.Combine(_workspace, "sample.txt");
        await File.WriteAllTextAsync(file, "x x x");
        var tool = new EditFileTool(_workspace);

        var result = await tool.ExecuteAsync(
            """{"path":"sample.txt","oldText":"x","newText":"y","replaceAll":true}""");

        using var json = JsonDocument.Parse(result);
        Assert.Equal("sample.txt", json.RootElement.GetProperty("path").GetString());
        Assert.Equal(3, json.RootElement.GetProperty("replacements").GetInt32());
        Assert.Equal("y y y", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task EditFile_PreparedExecutionRejectsChangedFile()
    {
        var file = Path.Combine(_workspace, "race.txt");
        await File.WriteAllTextAsync(file, "one two");
        var tool = new EditFileTool(_workspace);
        var prepared = tool.PrepareAction(
            """{"path":"race.txt","oldText":"two","newText":"three"}""");

        await File.WriteAllTextAsync(file, "one external");

        await Assert.ThrowsAnyAsync<IOException>(() => prepared.ExecuteAsync(CancellationToken.None));

        Assert.Equal("one external", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public void EditFile_RejectsEmptyOldText()
    {
        var tool = new EditFileTool(_workspace);

        Assert.ThrowsAny<ArgumentException>(() =>
        {
            _ = tool.PrepareAction("""{"path":"sample.txt","oldText":"","newText":"x"}""");
        });
    }
}
