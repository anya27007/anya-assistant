using AnyaAssistant.Application.Workspaces;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Application.Tests;

[TestClass]
public sealed class WorkspaceManagerTests
{
    private string _base = null!;

    [TestInitialize]
    public void Initialize()
    {
        _base = Path.Combine(Path.GetTempPath(), "AnyaWorkspaceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_base);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_base))
            Directory.Delete(_base, recursive: true);
    }

    [TestMethod]
    public void OpenExisting_MissingFolder_Throws()
    {
        try
        {
            new WorkspaceManager().OpenExisting(Path.Combine(_base, "missing"));
            Assert.Fail("Expected DirectoryNotFoundException.");
        }
        catch (DirectoryNotFoundException) { }

        Assert.IsFalse(Directory.Exists(Path.Combine(_base, "missing")));
    }

    [TestMethod]
    public void OpenOrCreate_CreatesFolderAndReturnsFullPath()
    {
        var target = Path.Combine(_base, "ws");

        var root = new WorkspaceManager().OpenOrCreate(target);

        Assert.AreEqual(Path.GetFullPath(target), root);
        Assert.IsTrue(Directory.Exists(root));
    }

    [TestMethod]
    public void Open_EmptyPath_Throws()
    {
        try
        {
            new WorkspaceManager().OpenExisting(" ");
            Assert.Fail("Expected ArgumentException.");
        }
        catch (ArgumentException) { }
    }

    [TestMethod]
    public void Open_DriveRoot_Throws()
    {
        var driveRoot = Path.GetPathRoot(_base)!;

        try
        {
            new WorkspaceManager().OpenExisting(driveRoot);
            Assert.Fail("Expected ArgumentException.");
        }
        catch (ArgumentException) { }
    }
}
