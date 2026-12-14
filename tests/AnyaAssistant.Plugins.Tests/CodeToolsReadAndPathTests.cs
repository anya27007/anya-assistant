using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class CodeToolsReadAndPathTests : IDisposable
{
    private string _workspace = null!;

    public CodeToolsReadAndPathTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaCodeReadTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
    }

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task ReadFile_ReturnsPagingMetadata()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "0123456789");
        var tool = new ReadFileTool(_workspace);

        var first = Parse(await tool.ExecuteAsync("""{"path":"sample.txt","offset":3,"limit":4}"""));
        Assert.Equal("sample.txt", first.GetProperty("path").GetString());
        Assert.Equal("3456", first.GetProperty("content").GetString());
        Assert.Equal(3, first.GetProperty("offset").GetInt32());
        Assert.Equal(7, first.GetProperty("nextOffset").GetInt32());
        Assert.True(first.GetProperty("truncated").GetBoolean());
        Assert.Equal(10, first.GetProperty("totalCharacters").GetInt32());

        var second = Parse(await tool.ExecuteAsync("""{"path":"sample.txt","offset":7,"limit":4}"""));
        Assert.Equal("789", second.GetProperty("content").GetString());
        Assert.Equal(7, second.GetProperty("offset").GetInt32());
        Assert.Equal(10, second.GetProperty("nextOffset").GetInt32());
        Assert.False(second.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task ReadFile_DefaultLimitIsTwentyThousandCharacters()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "long.txt"), new string('a', 25_000));
        var tool = new ReadFileTool(_workspace);

        var json = Parse(await tool.ExecuteAsync("""{"path":"long.txt"}"""));

        Assert.Equal(20_000, json.GetProperty("content").GetString()!.Length);
        Assert.Equal(0, json.GetProperty("offset").GetInt32());
        Assert.Equal(20_000, json.GetProperty("nextOffset").GetInt32());
        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.Equal(25_000, json.GetProperty("totalCharacters").GetInt32());
    }

    [Fact]
    public async Task ReadFile_OffsetAtEndReturnsEmptyAndBeyondEndThrows()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");
        var tool = new ReadFileTool(_workspace);

        var end = Parse(await tool.ExecuteAsync("""{"path":"sample.txt","offset":5}"""));
        Assert.Equal("", end.GetProperty("content").GetString());
        Assert.Equal(5, end.GetProperty("offset").GetInt32());
        Assert.Equal(5, end.GetProperty("nextOffset").GetInt32());
        Assert.False(end.GetProperty("truncated").GetBoolean());
        Assert.Equal(5, end.GetProperty("totalCharacters").GetInt32());

        await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(
            () => tool.ExecuteAsync("""{"path":"sample.txt","offset":6}"""));
    }

    [Fact]
    public async Task ReadFile_RejectsNegativeOffsetAndOutOfRangeLimit()
    {
        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");
        var tool = new ReadFileTool(_workspace);

        foreach (var arguments in new[]
        {
            """{"path":"sample.txt","offset":-1}""",
            """{"path":"sample.txt","limit":0}""",
            """{"path":"sample.txt","limit":200001}"""
        })
        {
            await Assert.ThrowsAnyAsync<ArgumentException>(() => tool.ExecuteAsync(arguments));
        }
    }

    [Fact]
    public async Task ReadFile_DoesNotSplitSurrogatePairsAtBoundaries()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_workspace, "emoji.txt"),
            "a😀b",
            new UTF8Encoding(false));
        var tool = new ReadFileTool(_workspace);

        var first = Parse(await tool.ExecuteAsync("""{"path":"emoji.txt","offset":0,"limit":1}"""));
        Assert.Equal("a", first.GetProperty("content").GetString());
        Assert.Equal(1, first.GetProperty("nextOffset").GetInt32());
        Assert.Equal(4, first.GetProperty("totalCharacters").GetInt32());

        var pair = Parse(await tool.ExecuteAsync("""{"path":"emoji.txt","offset":1,"limit":1}"""));
        Assert.Equal("😀", pair.GetProperty("content").GetString());
        Assert.Equal(1, pair.GetProperty("offset").GetInt32());
        Assert.Equal(3, pair.GetProperty("nextOffset").GetInt32());
        Assert.True(pair.GetProperty("truncated").GetBoolean());

        var inside = Parse(await tool.ExecuteAsync("""{"path":"emoji.txt","offset":2,"limit":2}"""));
        var content = inside.GetProperty("content").GetString()!;
        Assert.False(
            content.Length == 1 &&
            (char.IsSurrogate(content[0])));
        Assert.Equal("b", content);
        Assert.Equal(3, inside.GetProperty("offset").GetInt32());
        Assert.Equal(4, inside.GetProperty("nextOffset").GetInt32());
    }

    [Fact]
    public async Task ReadFile_RejectsFileOverOneMiB()
    {
        await File.WriteAllBytesAsync(
            Path.Combine(_workspace, "large.txt"),
            new byte[(1024 * 1024) + 1]);
        var tool = new ReadFileTool(_workspace);

        await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => tool.ExecuteAsync("""{"path":"large.txt"}"""));
    }

    [Fact]
    public void NormalizeFinalPath_HandlesExtendedAndUncPrefixes()
    {
        Assert.Equal(
            @"C:\work\file.txt",
            CodeToolBase.NormalizeFinalPath(@"\\?\C:\work\file.txt"));
        Assert.Equal(
            @"\\server\share\work\file.txt",
            CodeToolBase.NormalizeFinalPath(@"\\?\UNC\server\share\work\file.txt"));
        Assert.Equal(
            @"\\server\share\work\file.txt",
            CodeToolBase.NormalizeFinalPath(@"\\?\unc\server\share\work\file.txt"));
        Assert.Equal(
            @"C:\work\file.txt",
            CodeToolBase.NormalizeFinalPath(@"C:\work\file.txt"));
        Assert.Equal(
            @"\\server\share",
            CodeToolBase.NormalizeFinalPath(@"\\?\UNC\server\share"));
    }

    [Fact]
    public async Task OpenVerified_WorksThroughSubstDriveWhenAvailable()
    {
        if (!OperatingSystem.IsWindows())
            return;

        await File.WriteAllTextAsync(Path.Combine(_workspace, "sample.txt"), "hello");

        char? driveLetter = null;
        foreach (var candidate in "ZYXWVUTSRQPONMLKJIHGFED".ToCharArray())
        {
            if (!Directory.Exists($"{candidate}:\\"))
            {
                driveLetter = candidate;
                break;
            }
        }

        if (driveLetter is null)
            return;

        var subst = $"{driveLetter}:";
        var mapped = TrySubst($"{subst} \"{_workspace}\"");
        if (!mapped || !File.Exists($"{subst}\\sample.txt"))
        {
            if (mapped)
                TrySubst($"{subst} /D");
            return;
        }

        try
        {
            var tool = new ReadFileTool($"{subst}\\");
            var json = Parse(await tool.ExecuteAsync("""{"path":"sample.txt"}"""));
            Assert.Equal("hello", json.GetProperty("content").GetString());
        }
        finally
        {
            TrySubst($"{subst} /D");
        }
    }

    private static bool TrySubst(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "subst.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null)
                return false;
            process.WaitForExit(10_000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
