// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Tests.Hosting;
public sealed class CliSettingsResolverTests
{
    [Fact]
    public void Resolve_ArgumentOverridesConfiguration ()
    {
        CliOptions options = new () { DataDirectory = "from-argument" };

        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            BuildConfiguration (("DataDirectory", "from-config")),
            outputRedirected: false);

        Assert.Equal ("from-argument", settings.DataDirectory);
    }

    [Fact]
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

            Assert.Equal ("from-environment", settings.DataDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_DataDirectory", previous);
        }
    }

    [Fact]
    public void Resolve_ConfigurationOverridesDefault ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (("DataDirectory", "from-config")),
            outputRedirected: false);

        Assert.Equal ("from-config", settings.DataDirectory);
    }

    [Fact]
    public void Resolve_DefaultUsedWhenNothingConfigured ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (),
            outputRedirected: false);

        Assert.Contains ("AnyaAssistant", settings.DataDirectory);
    }

    [Fact]
    public void Resolve_AnyaDataEnvironmentIsUsedWhenNothingConfigured ()
    {
        string? previousData = Environment.GetEnvironmentVariable ("ANYA_DATA");
        string? previousStudio = Environment.GetEnvironmentVariable ("ANYA_STUDIO_DATA");

        try
        {
            Environment.SetEnvironmentVariable ("ANYA_DATA", "from-anya-data");
            Environment.SetEnvironmentVariable ("ANYA_STUDIO_DATA", "from-studio-data");

            CliSettings settings = CliSettingsResolver.Resolve (
                new CliOptions (),
                BuildConfiguration (),
                outputRedirected: false);

            Assert.Equal ("from-anya-data", settings.DataDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_DATA", previousData);
            Environment.SetEnvironmentVariable ("ANYA_STUDIO_DATA", previousStudio);
        }
    }

    [Fact]
    public void Resolve_AnyaStudioDataEnvironmentIsLegacyAlias ()
    {
        string? previousData = Environment.GetEnvironmentVariable ("ANYA_DATA");
        string? previousStudio = Environment.GetEnvironmentVariable ("ANYA_STUDIO_DATA");

        try
        {
            Environment.SetEnvironmentVariable ("ANYA_DATA", null);
            Environment.SetEnvironmentVariable ("ANYA_STUDIO_DATA", "from-studio-data");

            CliSettings settings = CliSettingsResolver.Resolve (
                new CliOptions (),
                BuildConfiguration (),
                outputRedirected: false);

            Assert.Equal ("from-studio-data", settings.DataDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("ANYA_DATA", previousData);
            Environment.SetEnvironmentVariable ("ANYA_STUDIO_DATA", previousStudio);
        }
    }

    [Fact]
    public void Resolve_LogLevelArgumentOverridesConfiguration ()
    {
        CliOptions options = new () { RequestedLogLevel = "warn" };

        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            BuildConfiguration (("LogLevel", "error")),
            outputRedirected: false);

        Assert.Equal (LogLevel.Warning, settings.LogLevel);
    }

    [Theory]
    [InlineData ("trace", LogLevel.Trace)]
    [InlineData ("debug", LogLevel.Debug)]
    [InlineData ("info", LogLevel.Information)]
    [InlineData ("information", LogLevel.Information)]
    [InlineData ("warn", LogLevel.Warning)]
    [InlineData ("warning", LogLevel.Warning)]
    [InlineData ("error", LogLevel.Error)]
    [InlineData ("critical", LogLevel.Critical)]
    [InlineData ("none", LogLevel.None)]
    public void Resolve_LogLevelNamesAreMapped (string value, LogLevel expected)
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (("LogLevel", value)),
            outputRedirected: false);

        Assert.Equal (expected, settings.LogLevel);
    }

    [Fact]
    public void Resolve_RedirectedOutputDisablesColor ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (),
            outputRedirected: true);

        Assert.False (settings.UseColor);
    }

    [Fact]
    public void Resolve_NoColorOptionDisablesColor ()
    {
        CliOptions options = new () { NoColor = true };

        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            BuildConfiguration (),
            outputRedirected: false);

        Assert.False (settings.UseColor);
    }

    [Fact]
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

            Assert.False (settings.UseColor);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("NO_COLOR", previous);
        }
    }

    [Fact]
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

            Assert.True (settings.UseColor);
        }
        finally
        {
            Environment.SetEnvironmentVariable ("NO_COLOR", previous);
        }
    }

    [Fact]
    public void Resolve_ConfigurationJsonEnablesJson ()
    {
        CliSettings settings = CliSettingsResolver.Resolve (
            new CliOptions (),
            BuildConfiguration (("Json", "true")),
            outputRedirected: false);

        Assert.True (settings.Json);
    }

    [Fact]
    public void Resolve_InvalidConfiguredLogLevelThrows ()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException> (
            () =>
            {
                CliSettingsResolver.Resolve (
                    new CliOptions (),
                    BuildConfiguration (("LogLevel", "verbose")),
                    outputRedirected: false);
            });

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
