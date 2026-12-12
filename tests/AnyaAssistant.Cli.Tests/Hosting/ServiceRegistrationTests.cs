// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Input;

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
}
