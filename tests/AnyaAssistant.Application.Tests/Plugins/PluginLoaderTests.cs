using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using Xunit;

namespace AnyaAssistant.Application.Tests.Plugins;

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProvidersRequireTrust(bool trusted)
    {
        string root = CreateTempRoot();
        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest.Replace(".SamplePlugin", ".ProviderExample",
                StringComparison.Ordinal), copySampleAssembly: true);
            using PluginLoader loader = new(root, trusted ? "sample.hello" : "");
            Assert.Empty(loader.LoadInto(new ToolRegistry()).Failures);
            const string id = "plugin.sample.hello";
            if (!trusted)
            {
                Assert.Empty(loader.ProviderNames<IBrainPlugin>());
                Assert.Throws<InvalidOperationException>(() => loader.ResolveProvider<ISearchPlugin>(id));
                return;
            }

            Assert.Equal(id, Assert.Single(loader.ProviderNames<IBrainPlugin>()));
            Assert.Equal("offline-demo", loader.ResolveProvider<IBrainPlugin>(id).Model);
            ISearchPlugin search = loader.ResolveProvider<ISearchPlugin>(id);
            Assert.Equal("https://example.org/?q=a%20b", Assert.Single(await search.SearchAsync("a b", 1)).Url);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public void DeferredProviderRechecksLockAndCannotBeUsedWhileDisabled()
    {
        string root = CreateTempRoot();
        try
        {
            const string id = "sample.hello";
            CreatePlugin(root, id, SampleManifest.Replace(".SamplePlugin", ".ProviderExample",
                StringComparison.Ordinal), copySampleAssembly: true);
            using (var first = new PluginLoader(root, id)) first.LoadInto(new ToolRegistry());
            string path = Path.Combine(root, "plugins.lock");
            string original = File.ReadAllText(path);
            var tools = new ToolRegistry();
            using var loader = new PluginLoader(root, id)
            {
                DisabledPlugins = new Dictionary<string, string[]> { [id] = [] }
            };
            Assert.Empty(loader.LoadInto(tools).Plugins);
            Assert.Single(loader.DeferredPlugins);
            File.WriteAllText(path, "{}");
            Assert.Throws<InvalidOperationException>(() => loader.LoadDeferred(id, tools));
            Assert.Empty(loader.Report.Plugins);
            File.WriteAllText(path, original);
            loader.LoadDeferred(id, tools);
            Assert.Empty(loader.DeferredPlugins);
            Assert.Empty(loader.ProviderNames<ISearchPlugin>());
            Assert.Throws<InvalidOperationException>(() => loader.ResolveProvider<ISearchPlugin>("plugin." + id));
            loader.DisabledPlugins = new Dictionary<string, string[]>();
            Assert.Single(loader.ProviderNames<ISearchPlugin>());
            Assert.Single(loader.ProviderNames<IBrainPlugin>());
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public void BundledPluginsRequireLockAndAcceptStandardEntryPoint()
    {
        string root = CreateTempRoot();
        try
        {
            string bundled = Path.Combine(root, "bundled");
            CreatePlugin(bundled, "sample.hello", SampleManifest, copySampleAssembly: true);
            using var missingLock = new PluginLoader(root) { BundledDirectory = bundled };
            var rejected = missingLock.LoadInto(new ToolRegistry());
            Assert.Empty(rejected.Plugins);
            Assert.Contains("plugins.lock", Assert.Single(rejected.Failures).Message);

            const string dll = "AnyaAssistant.Plugins.Sample.dll";
            var hash = SHA256.HashData(File.ReadAllBytes(Path.Combine(bundled, "sample.hello", dll)));
            File.WriteAllText(Path.Combine(bundled, "plugins.lock"),
                JsonSerializer.Serialize(new Dictionary<string, string> { [dll] = Convert.ToHexString(hash) }));
            using var loader = new PluginLoader(root) { BundledDirectory = bundled };
            var report = loader.LoadInto(new ToolRegistry());
            Assert.Empty(report.Failures);
            Assert.True(Assert.Single(report.Plugins).Trusted);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public void LoadInto_LoadsPluginAndRegistersTools()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.Equal(0, report.Failures.Count);
            Assert.Equal(1, report.Plugins.Count);
            Assert.Equal("sample.hello", report.Plugins[0].Manifest.Id);
            Assert.Equal(1, report.Plugins[0].Tools.Count);
            Assert.False(report.Plugins[0].Trusted);

            ITool? tool = registry.Get("sample.hello");

            Assert.NotNull(tool);
            Assert.Equal(RiskLevel.Dangerous, tool.RiskLevel);
            Assert.Equal(
                """{"message":"Привет из sample-плагина!"}""",
                tool.ExecuteAsync("{}").GetAwaiter().GetResult());
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public void LoadInto_FirstLoad_CreatesLockFileWithSha256()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root);

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.Equal(0, report.Failures.Count);
            string lockPath = Path.Combine(root, "plugins.lock");
            Assert.True(File.Exists(lockPath));

            Dictionary<string, string>? entries =
                JsonSerializer.Deserialize<Dictionary<string, string>>(
                    File.ReadAllText(lockPath));
            Assert.NotNull(entries);
            const string fileName = "AnyaAssistant.Plugins.Sample.dll";
            Assert.True(entries.ContainsKey(fileName));

            byte[] bytes = File.ReadAllBytes(Path.Combine(
                root,
                "sample.hello",
                fileName));
            string expected = Convert
                .ToHexString(SHA256.HashData(bytes))
                .ToLowerInvariant();
            Assert.Equal(expected, entries[fileName]);
            Assert.Equal(
                0,
                Directory.GetFiles(root, "*.tmp").Length);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public void LoadInto_LockHashMismatch_RejectsPlugin()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry firstRegistry = new();
            using (PluginLoader firstLoader = new(root))
            {
                firstLoader.LoadInto(firstRegistry);
            }

            string lockPath = Path.Combine(root, "plugins.lock");
            Dictionary<string, string> entries =
                JsonSerializer.Deserialize<Dictionary<string, string>>(
                    File.ReadAllText(lockPath))!;
            entries["AnyaAssistant.Plugins.Sample.dll"] = new string('0', 64);
            File.WriteAllText(lockPath, JsonSerializer.Serialize(entries));

            ToolRegistry secondRegistry = new();
            using PluginLoader secondLoader = new(root);

            PluginLoadReport report = secondLoader.LoadInto(secondRegistry);

            Assert.Equal(0, report.Plugins.Count);
            Assert.Equal(1, report.Failures.Count);
            Assert.Contains("не совпадает", report.Failures[0].Message);
            Assert.Equal(0, secondRegistry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
    public void LoadInto_TrustedPlugin_KeepsOwnRiskLevel()
    {
        string root = CreateTempRoot();

        try
        {
            CreatePlugin(root, "sample.hello", SampleManifest, copySampleAssembly: true);
            ToolRegistry registry = new();
            using PluginLoader loader = new(root, "other.id; sample.hello");

            PluginLoadReport report = loader.LoadInto(registry);

            Assert.Equal(0, report.Failures.Count);
            Assert.True(report.Plugins[0].Trusted);
            ITool? tool = registry.Get("sample.hello");
            Assert.NotNull(tool);
            Assert.Equal(RiskLevel.Safe, tool.RiskLevel);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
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

            Assert.Equal(1, second.Plugins.Count);
            Assert.Equal(1, registry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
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

            Assert.Equal(0, report.Failures.Count);
            Assert.Equal(0, report.Plugins.Count);
            Assert.Equal(0, registry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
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

            Assert.Equal(1, report.Failures.Count);
            Assert.Contains("каталог плагина",
                report.Failures[0].Message);
            Assert.Equal(0, registry.GetAll().Count);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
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

            Assert.Equal(1, report.Failures.Count);
            Assert.Contains("уже зарегистрирован",
                report.Failures[0].Message);
            Assert.Same(existing, registry.Get("sample.hello"));
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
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

            Assert.Equal(1, report.Failures.Count);
            Assert.Equal(1, report.Plugins.Count);
            Assert.NotNull(registry.Get("sample.hello"));
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Fact]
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

        Assert.True(projects.Length >= 4, "Не найдены проекты плагинов.");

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

                Assert.True(
                    fileName == "AnyaAssistant.Abstractions.csproj",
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
