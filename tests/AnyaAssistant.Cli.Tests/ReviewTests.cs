using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Cli.Ui;

namespace AnyaAssistant.Cli.Tests;
public sealed class ReviewTests
{
    [Fact]
    public void ChatPreservesInputWhileSendingAndAcceptsConfirmations()
    {
        Assert.True (ChatWindow.KeepDraft(true, false));
        Assert.False (ChatWindow.KeepDraft(true, true));
        Assert.False (ChatWindow.KeepDraft(false, false));
    }

    [Fact]
    public void LoaderRejectsIncompatibleApiBeforeOpeningDll()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var path = temp.CreateSubdirectory("example").FullName;
            File.WriteAllText(Path.Combine(path, "plugin.json"),
                """{"apiVersion":2,"id":"example","name":"Example","version":"1","assembly":"missing.dll","entryType":"Sample"}""");
            using var loader = new PluginLoader(temp.FullName);
            var report = loader.LoadInto(new ToolRegistry());
            Assert.Contains("API", report.Failures.Single().Message);
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void PluginProjectsReferenceOnlyTheSdk()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AnyaAssistant.slnx")))
            root = root.Parent;
        Assert.NotNull (root);
        var plugins = new[] { "src", "samples" }.SelectMany(folder =>
            Directory.EnumerateDirectories(Path.Combine(root.FullName, folder), "AnyaAssistant.Plugins.*"));
        foreach (var directory in plugins)
        {
            var project = System.Xml.Linq.XDocument.Load(Directory.GetFiles(directory, "*.csproj").Single());
            var reference = project.Descendants("ProjectReference").Single().Attribute("Include")!.Value;
            Assert.Equal ("AnyaAssistant.Abstractions.csproj", Path.GetFileName(reference.Replace('\\', '/')));
        }
    }
}
