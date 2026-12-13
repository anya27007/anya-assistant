using System.Xml.Linq;

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Application.Tests.Plugins;

[TestClass]
public sealed class PluginLoaderTests
{
    private const string SampleManifest = """
        {
          "id": "sample.hello",
          "name": "Sample Hello Plugin",
          "version": "1.0.0",
          "assembly": "AnyaAssistant.Plugins.Sample.dll",
          "entryType": "AnyaAssistant.Plugins.Sample.SamplePlugin"
        }
        """;

    [TestMethod]
    public void LoadInto_LoadsPluginAndRegistersTools()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.AreEqual(0, report.Failures.Count);
            Assert.AreEqual(1, report.Plugins.Count);
            Assert.AreEqual("sample.hello", report.Plugins[0].Manifest.Id);
            Assert.AreEqual(1, report.Plugins[0].Tools.Count);

            ITool? tool = registry.Get("sample.hello");

            Assert.IsNotNull(tool);
            Assert.AreEqual(RiskLevel.Safe, tool.RiskLevel);
            Assert.AreEqual(
                """{"message":"Привет из sample-плагина!"}""",
                tool.ExecuteAsync("{}").GetAwaiter().GetResult());
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [TestMethod]
    public void LoadInto_SecondCall_DoesNotRegisterToolsAgain()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            loader.LoadInto(registry);
            PluginLoadReport second = loader.LoadInto(registry);

            Assert.AreEqual(1, second.Plugins.Count);
            Assert.AreEqual(1, registry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [TestMethod]
    public void LoadInto_DisabledPlugin_IsSkipped()
    {
        string root = CreateTempRoot();

        try
        {
            string manifest = SampleManifest.Replace(
                "\"entryType\"",
                "\"enabled\": false,\n  \"entryType\"",
                StringComparison.Ordinal);
            CreatePlugin(root, "sample.hello", manifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.AreEqual(0, report.Failures.Count);
            Assert.AreEqual(0, report.Plugins.Count);
            Assert.AreEqual(0, registry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [TestMethod]
    public void LoadInto_AssemblyOutsidePluginDirectory_RecordsFailure()
    {
        string root = CreateTempRoot();

        try
        {
            string manifest = SampleManifest.Replace(
                "AnyaAssistant.Plugins.Sample.dll",
                "../outside.dll",
                StringComparison.Ordinal);
            CreatePlugin(root, "sample.hello", manifest);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.AreEqual(1, report.Failures.Count);
            StringAssert.Contains(
                report.Failures[0].Message,
                "каталог плагина");
            Assert.AreEqual(0, registry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [TestMethod]
    public void LoadInto_DuplicateToolName_RecordsFailureAndKeepsExistingTool()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            SimpleTool existing = new("sample.hello");
            registry.Register(existing);
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.AreEqual(1, report.Failures.Count);
            StringAssert.Contains(
                report.Failures[0].Message,
                "уже зарегистрирован");
            Assert.AreSame(existing, registry.Get("sample.hello"));
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [TestMethod]
    public void LoadInto_BrokenPlugin_DoesNotBlockOtherPlugins()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "a-broken", "{ not json", copySampleAssembly: false);
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.AreEqual(1, report.Failures.Count);
            Assert.AreEqual(1, report.Plugins.Count);
            Assert.IsNotNull(registry.Get("sample.hello"));
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [TestMethod]
    public void ExternalPluginProjects_ReferenceOnlyAbstractions()
    {
        string root = FindRepositoryRoot();
        string srcPlugins = Path.Combine(root, "src");
        string[] projects = Directory
            .GetDirectories(srcPlugins, "AnyaAssistant.Plugins.*")
            .Append(Path.Combine(
                root,
                "samples",
                "AnyaAssistant.Plugins.Sample"))
            .Select(directory => Directory.GetFiles(
                directory,
                "*.csproj",
                SearchOption.TopDirectoryOnly))
            .SelectMany(files => files)
            .ToArray();

        Assert.IsTrue(projects.Length >= 4, "Не найдены проекты плагинов.");

        foreach (string project in projects)
        {
            XDocument document = XDocument.Load(project);

            foreach (XElement reference in document
                .Descendants()
                .Where(element => element.Name.LocalName == "ProjectReference"))
            {
                string? include = reference.Attribute("Include")?.Value;
                string? fileName = include is null
                    ? null
                    : Path.GetFileName(include);

                Assert.AreEqual(
                    "AnyaAssistant.Abstractions.csproj",
                    fileName,
                    $"Плагин {project} ссылается на {include}.");
            }
        }
    }

    private static string CreateTempRoot()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "anya-plugin-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void CreatePlugin(
        string root,
        string directoryName,
        string manifest,
        bool copySampleAssembly = false)
    {
        string directory = Path.Combine(root, directoryName);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "plugin.json"), manifest);

        if (copySampleAssembly)
        {
            string source = Path.Combine(
                AppContext.BaseDirectory,
                "AnyaAssistant.Plugins.Sample.dll");
            File.Copy(
                source,
                Path.Combine(directory, "AnyaAssistant.Plugins.Sample.dll"));
        }
    }

    private static void DeleteTempRoot(string root)
    {
        // Сборка плагина остаётся заблокированной, пока collectible
        // AssemblyLoadContext не собран GC. Удаление — best effort.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        try
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AnyaAssistant.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Корень репозитория не найден.");
    }

    private sealed class SimpleTool(string name) : ITool
    {
        public string Name => name;

        public string Description => "Test tool";

        public RiskLevel RiskLevel => RiskLevel.Safe;

        public string ParametersJsonSchema => "{}";

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default) =>
            Task.FromResult("ok");
    }
}
