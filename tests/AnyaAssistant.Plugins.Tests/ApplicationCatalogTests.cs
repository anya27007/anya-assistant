using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Platform.Applications;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Plugins.Tests;

[TestClass]
public sealed class ApplicationCatalogTests
{
    private string _root = null!;

    [TestInitialize]
    public void Initialize()
    {
        _root = Path.Combine(Path.GetTempPath(), "AnyaCatalogTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public void Find_RanksExactThenPrefixThenContains()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1,
            App("Code Helper Tools"), App("Visual Studio Code"), App("Code"), App("Codeblocks"))]);

        var names = catalog.Find("code").Select(a => a.Name).ToArray();

        Assert.AreEqual("Code", names[0]);
        Assert.AreEqual("Codeblocks", names[1]);
        Assert.AreEqual(4, names.Length);
    }

    [TestMethod]
    public void Find_UsesRussianAlias()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1, App("Discord"))]);

        Assert.AreEqual("Discord", catalog.Find("дискорд")[0].Name);
    }

    [TestMethod]
    public void Find_IgnoresSpacesAndCase()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1, App("Visual Studio"))]);

        Assert.AreEqual(1, catalog.Find("VISUALSTUDIO").Count);
    }

    [TestMethod]
    public void Find_TooShortQuery_ReturnsNothing()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1, App("Discord"))]);

        Assert.AreEqual(0, catalog.Find("d").Count);
        Assert.AreEqual(0, catalog.Find(" ").Count);
    }

    [TestMethod]
    public void Find_SameNameFromTwoSources_HigherPriorityWins()
    {
        var low = new InstalledApplication("Discord", Path.GetFullPath("low.exe"), "Low");
        var high = new InstalledApplication("Discord", Path.GetFullPath("high.lnk"), "High");
        var catalog = new ApplicationCatalog([new FakeSource(10, low), new FakeSource(50, high)]);

        var found = catalog.Find("discord");

        Assert.AreEqual(1, found.Count);
        Assert.AreEqual("High", found[0].Source);
    }

    [TestMethod]
    public void Find_BrokenSource_DoesNotBreakOthers()
    {
        var catalog = new ApplicationCatalog([new ThrowingSource(), new FakeSource(1, App("Discord"))]);

        Assert.AreEqual(1, catalog.Find("discord").Count);
    }

    [TestMethod]
    public void Find_CachesUntilRefresh()
    {
        var source = new FakeSource(1, App("Discord"));
        var catalog = new ApplicationCatalog([source]);

        catalog.Find("discord");
        catalog.Find("discord");
        Assert.AreEqual(1, source.EnumerateCalls);

        catalog.Refresh();
        catalog.Find("discord");
        Assert.AreEqual(2, source.EnumerateCalls);
    }

    [TestMethod]
    public void Find_ReloadsAfterCacheLifetime()
    {
        var now = DateTimeOffset.UtcNow;
        var source = new FakeSource(1, App("Discord"));
        var catalog = new ApplicationCatalog([source], TimeSpan.FromMinutes(1), () => now);

        catalog.Find("discord");
        now = now.AddMinutes(2);
        catalog.Find("discord");

        Assert.AreEqual(2, source.EnumerateCalls);
    }

    [TestMethod]
    public void FolderSource_FindsExeMatchingFolderName_AndSkipsUninstaller()
    {
        var folder = Path.Combine(_root, "Mozilla Firefox");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "firefox.exe"), "");
        File.WriteAllText(Path.Combine(folder, "uninstall.exe"), "");
        File.WriteAllText(Path.Combine(folder, "crashreporter.exe"), "");

        var found = new FolderApplicationSource([_root]).Enumerate(CancellationToken.None).ToArray();

        Assert.AreEqual(1, found.Length);
        Assert.AreEqual("Mozilla Firefox", found[0].Name);
        Assert.AreEqual(Path.Combine(folder, "firefox.exe"), found[0].Path);
    }

    [TestMethod]
    public void FolderSource_FindsExeInSubfolder()
    {
        var folder = Path.Combine(_root, "Git");
        Directory.CreateDirectory(Path.Combine(folder, "bin"));
        File.WriteAllText(Path.Combine(folder, "bin", "git.exe"), "");

        var found = new FolderApplicationSource([_root]).Enumerate(CancellationToken.None).ToArray();

        Assert.AreEqual(1, found.Length);
        Assert.AreEqual("Git", found[0].Name);
    }

    [TestMethod]
    public void FolderSource_SkipsSystemFolders_AndMissingRoots()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Common Files"));
        File.WriteAllText(Path.Combine(_root, "Common Files", "common.exe"), "");

        var found = new FolderApplicationSource([_root, Path.Combine(_root, "nope")])
            .Enumerate(CancellationToken.None).ToArray();

        Assert.AreEqual(0, found.Length);
    }

    [TestMethod]
    public void StartMenuSource_FindsShortcuts_AndSkipsUninstall()
    {
        var folder = Path.Combine(_root, "Discord Inc");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Discord.lnk"), "");
        File.WriteAllText(Path.Combine(folder, "Uninstall Discord.lnk"), "");

        var found = new StartMenuApplicationSource([_root]).Enumerate(CancellationToken.None).ToArray();

        Assert.AreEqual(1, found.Length);
        Assert.AreEqual("Discord", found[0].Name);
        Assert.AreEqual("StartMenu", found[0].Source);
    }

    [TestMethod]
    public void StaticSource_AcceptsOnlyFullyQualifiedPaths()
    {
        var source = new StaticApplicationSource(new Dictionary<string, string>
        {
            ["ok"] = Path.GetFullPath("ok.exe"),
            ["relative"] = "relative.exe"
        });

        var found = source.Enumerate(CancellationToken.None).ToArray();

        Assert.AreEqual(1, found.Length);
        Assert.AreEqual("ok", found[0].Name);
    }

    private static InstalledApplication App(string name) =>
        new(name, Path.GetFullPath(name + ".exe"), "Test");

    private sealed class FakeSource(int priority, params InstalledApplication[] apps) : IApplicationSource
    {
        public int EnumerateCalls { get; private set; }
        public int Priority => priority;

        public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
        {
            EnumerateCalls++;
            return apps;
        }
    }

    private sealed class ThrowingSource : IApplicationSource
    {
        public int Priority => 1;

        public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken) =>
            throw new UnauthorizedAccessException();
    }
}
