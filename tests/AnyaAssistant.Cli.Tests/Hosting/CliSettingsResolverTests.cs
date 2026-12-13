// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Tests.Hosting;

[TestClass]
public sealed class CliSettingsResolverTests
{
    [TestMethod]
    public void Resolve_ArgumentOverridesConfiguration ()
    {
        CliOptions options = new () { DataDirectory = "from-argument" };

        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            BuildConfiguration (("DataDirectory", "from-config")),
            outputRedirected: false);

        Assert.AreEqual ("from-argument", settings.DataDirectory);
    }

    [TestMethod]
    public void Resolve_EnvironmentOverridesAppSettings ()
    {
        string? previous = Environment.GetEnvironmentVariable ("ANYA_DataDirectory");

        try
        {
            Environment.SetEnvironmentVariable ("ANYA_DataDirectory", "from-environment");

            IConfigurationRoot configuration = new ConfigurationBuilder ()
                .AddInMemoryCollection (new Dictionary<string, string?>
                {
                    ["DataDirectory"] = "from-config"
                })
                .AddEnvironmentVariables (prefix: "ANYA_")
                .Build ();

            CliSettings settings = CliSettingsResolver.Resolve (
                new CliOptions (),
                configuration,
                outputRedirected: false);

            Assert.AreEqual ("from-environment", settings.DataDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_DataDirectory", previous);
        }
    }

    [TestMethod]
    public void Resolve_ConfigurationOverridesDefault ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (("DataDirectory", "from-config")),
            outputRedirected: false);

        Assert.AreEqual ("from-config", settings.DataDirectory);
    }

    [TestMethod]
    public void Resolve_DefaultUsedWhenNothingConfigured ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (),
            outputRedirected: false);

        Assert.Contains ("AnyaAssistant", settings.DataDirectory);
    }

    [TestMethod]
    public void Resolve_LogLevelArgumentOverridesConfiguration ()
    {
        CliOptions options = new () { RequestedLogLevel = "warn" };

        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            BuildConfiguration (("LogLevel", "error")),
            outputRedirected: false);

        Assert.AreEqual (LogLevel.Warning, settings.LogLevel);
    }

    [TestMethod]
    [DataRow ("trace", LogLevel.Trace)]
    [DataRow ("debug", LogLevel.Debug)]
    [DataRow ("info", LogLevel.Information)]
    [DataRow ("warn", LogLevel.Warning)]
    [DataRow ("error", LogLevel.Error)]
    public void Resolve_LogLevelNamesAreMapped (string value, LogLevel expected)
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (("LogLevel", value)),
            outputRedirected: false);

        Assert.AreEqual (expected, settings.LogLevel);
    }

    [TestMethod]
    public void Resolve_RedirectedOutputDisablesColor ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (),
            outputRedirected: true);

        Assert.IsFalse (settings.UseColor);
    }

    [TestMethod]
    public void Resolve_NoColorOptionDisablesColor ()
    {
        CliOptions options = new () { NoColor = true };

        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            BuildConfiguration (),
            outputRedirected: false);

        Assert.IsFalse (settings.UseColor);
    }

    [TestMethod]
    public void Resolve_NoColorEnvironmentDisablesColor ()
    {
        string? previous = Environment.GetEnvironmentVariable ("NO_COLOR");

        try
        {
            Environment.SetEnvironmentVariable ("NO_COLOR", "1");

            CliSettings settings = CliSettingsResolver.Resolve (
                new CliOptions (),
                BuildConfiguration (),
                outputRedirected: false);

            Assert.IsFalse (settings.UseColor);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("NO_COLOR", previous);
        }
    }

    [TestMethod]
    public void Resolve_ColorEnabledByDefault ()
    {
        string? previous = Environment.GetEnvironmentVariable ("NO_COLOR");

        try
        {
            Environment.SetEnvironmentVariable ("NO_COLOR", null);

            CliSettings settings = CliSettingsResolver.Resolve (
                new CliOptions (),
                BuildConfiguration (),
                outputRedirected: false);

            Assert.IsTrue (settings.UseColor);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("NO_COLOR", previous);
        }
    }

    [TestMethod]
    public void Resolve_ConfigurationJsonEnablesJson ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (("Json", "true")),
            outputRedirected: false);

        Assert.IsTrue (settings.Json);
    }

    [TestMethod]
    public void Resolve_InvalidConfiguredLogLevelThrows ()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException> (
            () => CliSettingsResolver.Resolve (
                new CliOptions (),
                BuildConfiguration (("LogLevel", "verbose")),
                outputRedirected: false));

        Assert.Contains ("verbose", exception.Message);
    }

    private static IConfigurationRoot BuildConfiguration (
        params (string Key, string? Value)[] values)
    {
        Dictionary<string, string?> data = new (StringComparer.OrdinalIgnoreCase);

        foreach ((string key, string? value) in values)
        {
            data[key] = value;
        }

        return new ConfigurationBuilder ()
            .AddInMemoryCollection (data)
            .Build ();
    }
}
