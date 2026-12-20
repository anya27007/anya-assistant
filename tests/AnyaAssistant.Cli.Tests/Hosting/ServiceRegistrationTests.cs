// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.DependencyInjection;

namespace AnyaAssistant.Cli.Tests.Hosting;
public sealed class ServiceRegistrationTests
{
    [Fact]
    public void ShouldUseJson_EnvironmentEnablesJsonForUsageErrors ()
    {
        string? previous = Environment.GetEnvironmentVariable ("ANYA_Json");

        try
        {
            Environment.SetEnvironmentVariable ("ANYA_Json", "true");

            Assert.True (ServiceRegistration.ShouldUseJson (new CliOptions ()));
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_Json", previous);
        }
    }

    [Fact]
    public void ShouldUseJson_OptionEnablesJsonWithoutConfiguration ()
    {
        CliOptions options = new () { Json = true };

        Assert.True (ServiceRegistration.ShouldUseJson (options));
    }

    [Fact]
    public void ResolveHistorySession_DefaultChatIsNotSavedWithoutOptIn ()
    {
        string? previous = Environment.GetEnvironmentVariable ("ANYA_SAVE_HISTORY");

        try
        {
            Environment.SetEnvironmentVariable ("ANYA_SAVE_HISTORY", null);

            Assert.Null (ServiceRegistration.ResolveHistorySession (null));
            Assert.Null (ServiceRegistration.ResolveHistorySession ("Основной"));
            Assert.Equal ("first", ServiceRegistration.ResolveHistorySession ("first"));
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_SAVE_HISTORY", previous);
        }
    }

    [Fact]
    public void ResolveHistorySession_AnySaveHistoryEnablesDefaultChat ()
    {
        string? previous = Environment.GetEnvironmentVariable ("ANYA_SAVE_HISTORY");

        try
        {
            Environment.SetEnvironmentVariable ("ANYA_SAVE_HISTORY", "1");

            Assert.Equal ("Основной", ServiceRegistration.ResolveHistorySession (null));
            Assert.Equal ("Основной", ServiceRegistration.ResolveHistorySession ("Основной"));
            Assert.Equal ("first", ServiceRegistration.ResolveHistorySession ("first"));
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_SAVE_HISTORY", previous);
        }
    }

    [Fact]
    public void Build_DoesNotLoadPluginsUntilToolRegistryIsResolved ()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory ();
        string? previousPlugins = Environment.GetEnvironmentVariable ("ANYA_Plugins__Directory");
        string? previousWorkspace = Environment.GetEnvironmentVariable ("ANYA_Workspace__Root");
        string? previousData = Environment.GetEnvironmentVariable ("ANYA_DataDirectory");
        TextWriter originalError = Console.Error;

        try
        {
            DirectoryInfo pluginDirectory = temp.CreateSubdirectory ("broken");
            File.WriteAllText (
                Path.Combine (pluginDirectory.FullName, "plugin.json"),
                """{"apiVersion":1,"id":"broken","name":"Broken","version":"1","assembly":"missing.dll","entryType":"Sample"}""");

            Environment.SetEnvironmentVariable ("ANYA_Plugins__Directory", temp.FullName);
            Environment.SetEnvironmentVariable ("ANYA_Workspace__Root", temp.FullName);
            Environment.SetEnvironmentVariable ("ANYA_DataDirectory", temp.FullName);

            using StringWriter errors = new ();
            Console.SetError (errors);

            using ServiceProvider provider = ServiceRegistration.Build (
                new CliOptions { NoConfig = true },
                warnOnDefaultWorkspace: false);

            Assert.DoesNotContain ("Плагин не загружен", errors.ToString ());

            _ = provider.GetRequiredService<ToolRegistry> ();
            Assert.Contains ("Плагин не загружен", errors.ToString ());
            var report = provider.GetRequiredService<PluginLoader>().Report;
            Assert.Single(report.Failures);
            Assert.Equal(new[] { "anya.code", "anya.system", "anya.web" },
                report.Plugins.Select(p => p.Manifest.Id).Order());
            Assert.All(report.Plugins, p =>
            {
                Assert.Equal(1, p.Manifest.ApiVersion);
                Assert.True(p.Trusted);
            });
        }
        finally
        {
            Console.SetError (originalError);
            Environment.SetEnvironmentVariable ("ANYA_Plugins__Directory", previousPlugins);
            Environment.SetEnvironmentVariable ("ANYA_Workspace__Root", previousWorkspace);
            Environment.SetEnvironmentVariable ("ANYA_DataDirectory", previousData);
            temp.Delete (recursive: true);
        }
    }
}
