// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Input;
using AnyaAssistant.Cli.Ui;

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
    /// <param name="options">Глобальные опции, разобранные из аргументов.</param>
    public static ServiceProvider Build (CliOptions options)
    {
        ArgumentNullException.ThrowIfNull (options);

        IConfigurationRoot configuration = BuildConfiguration (options);
        CliSettings settings = CliSettingsResolver.Resolve (
            options,
            configuration,
            Console.IsOutputRedirected);

        ServiceCollection services = new ();

        services.AddSingleton<IConfiguration> (configuration);
        services.AddSingleton (settings);

        services.AddLogging (builder => builder
            .AddProvider (new StderrLoggerProvider ())
            .AddDebug ()
            .SetMinimumLevel (settings.LogLevel));

        services.AddSingleton<IChatBackend, UnavailableChatBackend> ();

        services.AddSingleton<IChatCommand, ClearCommand> ();
        services.AddSingleton<IChatCommand, CloseCommand> ();
        services.AddSingleton<IChatCommand, HelpCommand> ();
        services.AddSingleton (provider => new ChatCommandRegistry (
            provider.GetServices<IChatCommand> ()));

        services.AddSingleton (provider => new CliCommandRouter (
            provider.GetServices<ICliCommand> ()));

        services.AddSingleton<InteractiveChatRunner> ();
        services.AddSingleton<CliApplication> ();

        return services.BuildServiceProvider (new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }

    /// <summary>
    /// Определяет JSON-режим до создания DI. Нужен для ошибок разбора, когда
    /// <c>--json</c> задан в конфигурации или переменной окружения.
    /// </summary>
    /// <param name="options">Опции, разобранные из аргументов.</param>
    public static bool ShouldUseJson (CliOptions options)
    {
        ArgumentNullException.ThrowIfNull (options);

        if (options.Json)
        {
            return true;
        }

        try
        {
            IConfigurationRoot configuration = BuildConfiguration (options);
            return CliSettingsResolver.ResolveJson (options, configuration);
        }
        catch (Exception)
        {
            // Ошибка конфигурации будет показана при обычном запуске.
            return false;
        }
    }

    private static IConfigurationRoot BuildConfiguration (CliOptions options)
    {
        string? configPath = options.ConfigPath;

        if (string.IsNullOrWhiteSpace (configPath))
        {
            configPath = Environment.GetEnvironmentVariable ("ANYA_CONFIG");
        }

        ConfigurationBuilder builder = new ();
        builder.SetBasePath (AppContext.BaseDirectory);

        if (!options.NoConfig)
        {
            bool optional = string.IsNullOrWhiteSpace (configPath);

            builder.AddJsonFile (
                optional ? "appsettings.json" : configPath!,
                optional: optional,
                reloadOnChange: false);
        }

        builder.AddEnvironmentVariables (prefix: "ANYA_");

        return builder.Build ();
    }
}
