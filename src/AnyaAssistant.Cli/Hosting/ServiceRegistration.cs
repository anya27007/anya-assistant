// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Корень композиции CLI-хоста: конфигурация, логирование и регистрация сервисов.
/// </summary>
internal static class ServiceRegistration
{
    /// <summary>
    /// Собирает DI-контейнер CLI-хоста.
    /// </summary>
    /// <param name="args">Аргументы командной строки (зарезервированы для будущих провайдеров).</param>
    public static ServiceProvider Build (string[]? args = null)
    {
        _ = args;

        IConfigurationRoot configuration = new ConfigurationBuilder ()
            .SetBasePath (AppContext.BaseDirectory)
            .AddJsonFile ("appsettings.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables (prefix: "ANYA_")
            .Build ();

        ServiceCollection services = new ();

        services.AddSingleton<IConfiguration> (configuration);

        services.AddLogging (builder => builder
            .AddDebug ()
            .SetMinimumLevel (LogLevel.Information));

        services.AddSingleton<CliArgumentParser> ();
        services.AddSingleton (new CliCommandRouter (Array.Empty<ICliCommand> ()));
        services.AddSingleton (new ChatCommandRegistry (ChatCommands.CreateDefault ()));
        services.AddSingleton<InteractiveChatRunner> ();
        services.AddSingleton<CliApplication> ();

        return services.BuildServiceProvider (new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }
}
