using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Platform.Applications;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class ApplicationCatalogTests : IDisposable
{
    private string _root = null!;

    public ApplicationCatalogTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "AnyaCatalogTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Find_RanksExactThenPrefixThenContains()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1,
            App("Code Helper Tools"), App("Visual Studio Code"), App("Code"), App("Codeblocks"))]);

        var names = catalog.Find("code").Select(a => a.Name).ToArray();

        Assert.Equal("Code", names[0]);
        Assert.Equal("Codeblocks", names[1]);
        Assert.Equal(4, names.Length);
    }

    [Fact]
    public void Find_SetsMatchKindForEachResult()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1,
            App("Code"), App("Codeblocks"), App("My Code"))]);

        var found = catalog.Find("code");

        Assert.Equal(MatchKind.Exact, found[0].MatchKind);
        Assert.Equal(MatchKind.Prefix, found[1].MatchKind);
        Assert.Equal(MatchKind.Contains, found[2].MatchKind);
    }

    [Fact]
    public void Find_ExactAliasMatch_ComesFirstWithExactKind()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1,
            App("Super Calculator"), App("Calculator"))]);

        var found = catalog.Find("калькулятор");

        Assert.Equal("Calculator", found[0].Name);
        Assert.Equal(MatchKind.Exact, found[0].MatchKind);
        Assert.Equal("Super Calculator", found[1].Name);
        Assert.Equal(MatchKind.Contains, found[1].MatchKind);
    }

    [Fact]
    public void Find_DefaultsToContainsMatchKind()
    {
        Assert.Equal(MatchKind.Contains, App("Discord").MatchKind);
    }

    [Fact]
    public void Find_UsesRussianAlias()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1, App("Discord"))]);

        Assert.Equal("Discord", catalog.Find("дискорд")[0].Name);
    }

    [Fact]
    public void Find_IgnoresSpacesAndCase()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1, App("Visual Studio"))]);

        Assert.Equal(1, catalog.Find("VISUALSTUDIO").Count);
    }

    [Fact]
    public void Find_TooShortQuery_ReturnsNothing()
    {
        var catalog = new ApplicationCatalog([new FakeSource(1, App("Discord"))]);

        Assert.Equal(0, catalog.Find("d").Count);
        Assert.Equal(0, catalog.Find(" ").Count);
    }

    [Fact]
    public void Find_SameNameFromTwoSources_HigherPriorityWins()
    {
        var low = new InstalledApplication("Discord", Path.GetFullPath("low.exe"), "Low");
        var high = new InstalledApplication("Discord", Path.GetFullPath("high.lnk"), "High");
        var catalog = new ApplicationCatalog([new FakeSource(10, low), new FakeSource(50, high)]);

        var found = catalog.Find("discord");

        Assert.Equal(1, found.Count);
        Assert.Equal("High", found[0].Source);
    }

    [Fact]
    public void Find_BrokenSource_DoesNotBreakOthers()
    {
        var catalog = new ApplicationCatalog([new ThrowingSource(), new FakeSource(1, App("Discord"))]);

        Assert.Equal(1, catalog.Find("discord").Count);
    }

    [Fact]
    public void Find_CachesUntilRefresh()
    {
        var source = new FakeSource(1, App("Discord"));
        var catalog = new ApplicationCatalog([source]);

        catalog.Find("discord");
        catalog.Find("discord");
        Assert.Equal(1, source.EnumerateCalls);

        catalog.Refresh();
        catalog.Find("discord");
        Assert.Equal(2, source.EnumerateCalls);
    }

    [Fact]
    public void Find_ReloadsAfterCacheLifetime()
    {
        var now = DateTimeOffset.UtcNow;
        var source = new FakeSource(1, App("Discord"));
        var catalog = new ApplicationCatalog([source], TimeSpan.FromMinutes(1), () => now);

        catalog.Find("discord");
        now = now.AddMinutes(2);
        catalog.Find("discord");

        Assert.Equal(2, source.EnumerateCalls);
    }

    [Fact]
    public void FolderSource_FindsExeMatchingFolderName_AndSkipsUninstaller()
    {
        var folder = Path.Combine(_root, "Mozilla Firefox");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "firefox.exe"), "");
        File.WriteAllText(Path.Combine(folder, "uninstall.exe"), "");
        File.WriteAllText(Path.Combine(folder, "crashreporter.exe"), "");

        var found = new FolderApplicationSource([_root]).Enumerate(CancellationToken.None).ToArray();

        Assert.Equal(1, found.Length);
        Assert.Equal("Mozilla Firefox", found[0].Name);
        Assert.Equal(Path.Combine(folder, "firefox.exe"), found[0].Path);
    }

    [Fact]
    public void FolderSource_FindsExeInSubfolder()
    {
        var folder = Path.Combine(_root, "Git");
        Directory.CreateDirectory(Path.Combine(folder, "bin"));
        File.WriteAllText(Path.Combine(folder, "bin", "git.exe"), "");

        var found = new FolderApplicationSource([_root]).Enumerate(CancellationToken.None).ToArray();

        Assert.Equal(1, found.Length);
        Assert.Equal("Git", found[0].Name);
    }

    [Fact]
    public void FolderSource_SkipsSystemFolders_AndMissingRoots()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Common Files"));
        File.WriteAllText(Path.Combine(_root, "Common Files", "common.exe"), "");

        var found = new FolderApplicationSource([_root, Path.Combine(_root, "nope")])
            .Enumerate(CancellationToken.None).ToArray();

        Assert.Equal(0, found.Length);
    }

    [Fact]
    public void StartMenuSource_FindsShortcuts_AndSkipsUninstall()
    {
        var folder = Path.Combine(_root, "Discord Inc");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Discord.lnk"), "");
        File.WriteAllText(Path.Combine(folder, "Uninstall Discord.lnk"), "");

        var found = new StartMenuApplicationSource([_root]).Enumerate(CancellationToken.None).ToArray();

        Assert.Equal(1, found.Length);
        Assert.Equal("Discord", found[0].Name);
        Assert.Equal("StartMenu", found[0].Source);
    }

    [Fact]
    public void StaticSource_AcceptsOnlyFullyQualifiedPaths()
    {
        var source = new StaticApplicationSource(new Dictionary<string, string>
        {
            ["ok"] = Path.GetFullPath("ok.exe"),
            ["relative"] = "relative.exe"
        });

        var found = source.Enumerate(CancellationToken.None).ToArray();

        Assert.Equal(1, found.Length);
        Assert.Equal("ok", found[0].Name);
    }

    [Fact]
    public void WindowsStoreSource_HasHigherPriorityThanFolderSource()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var store = new WindowsStoreApplicationSource();
        var folders = new FolderApplicationSource([]);

        Assert.Equal(20, store.Priority);
        Assert.True(store.Priority > folders.Priority);
    }

    [Fact]
    public void WindowsStoreSource_MapsFakeEntriesToAppsFolderTargets()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var source = new WindowsStoreApplicationSource(_ =>
        [
            new ShellAppsFolderEntry(" Calculator ", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
            new ShellAppsFolderEntry("Prefixed", @"shell:AppsFolder\Vendor.App_123!App"),
            new ShellAppsFolderEntry("FilePath", @"C:\Windows\notepad.exe"),
            new ShellAppsFolderEntry("Empty Aumid", ""),
            new ShellAppsFolderEntry("", "Valid.App_123!App")
        ]);

        var found = source.Enumerate(CancellationToken.None).ToArray();

        Assert.Equal(2, found.Length);
        Assert.Equal("Calculator", found[0].Name);
        Assert.Equal(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", found[0].Path);
        Assert.Equal("MicrosoftStore", found[0].Source);
        Assert.Equal("Prefixed", found[1].Name);
        Assert.Equal(@"shell:AppsFolder\Vendor.App_123!App", found[1].Path);
    }

    [Fact]
    public void WindowsStoreSource_FakeFailureReturnsEmptyList()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var source = new WindowsStoreApplicationSource(_ =>
            throw new InvalidOperationException("COM недоступен"));

        Assert.Equal(0, source.Enumerate(CancellationToken.None).Count());
    }

    [Fact]
    public void WindowsStoreSource_FakeCancellationPropagates()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var source = new WindowsStoreApplicationSource(token =>
        {
            token.ThrowIfCancellationRequested();
            return [];
        });

        Assert.Throws<OperationCanceledException>(() =>
        {
#pragma warning disable CA1416
            _ = source.Enumerate(cancellation.Token).ToArray();
#pragma warning restore CA1416
        });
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
