using AnyaAssistant.Application.Workspaces;
using Xunit;

namespace AnyaAssistant.Application.Tests;

public sealed class WorkspaceManagerTests : IDisposable
{
    private readonly string _base;

    public WorkspaceManagerTests()
    {
        _base = Path.Combine(Path.GetTempPath(), "AnyaWorkspaceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_base);
    }

    public void Dispose()
    {
        if (Directory.Exists(_base))
            Directory.Delete(_base, recursive: true);
    }

    [Fact]
    public void OpenExisting_MissingFolder_Throws()
    {
        Assert.Throws<DirectoryNotFoundException>(
            () => new WorkspaceManager().OpenExisting(Path.Combine(_base, "missing")));

        Assert.False(Directory.Exists(Path.Combine(_base, "missing")));
    }

    [Fact]
    public void OpenOrCreate_CreatesFolderAndReturnsFullPath()
    {
        var target = Path.Combine(_base, "ws");

        var root = new WorkspaceManager().OpenOrCreate(target);

        Assert.Equal(Path.GetFullPath(target), root);
        Assert.True(Directory.Exists(root));
    }

    [Fact]
    public void Open_EmptyPath_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => new WorkspaceManager().OpenExisting(" "));
    }

    [Fact]
    public void Open_DriveRoot_Throws()
    {
        var driveRoot = Path.GetPathRoot(_base)!;

        Assert.Throws<ArgumentException>(
            () => new WorkspaceManager().OpenExisting(driveRoot));
    }
}
