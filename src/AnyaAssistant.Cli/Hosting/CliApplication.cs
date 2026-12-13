// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Точка входа CLI-хоста: справка, версия, одна команда или интерактивный чат.
/// </summary>
internal sealed class CliApplication
{
    private readonly CliCommandRouter _router;
    private readonly InteractiveChatRunner _interactive;
    private readonly CliSettings _settings;
    private readonly ILogger<CliApplication> _logger;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Создаёт CLI-хост.
    /// </summary>
    /// <param name="router">Маршрутизатор CLI-команд.</param>
    /// <param name="interactive">Запуск интерактивного чата.</param>
    /// <param name="settings">Итоговые настройки CLI.</param>
    /// <param name="logger">Логгер CLI-хоста.</param>
    /// <param name="services">Провайдер прикладных сервисов для команд.</param>
    public CliApplication (
        CliCommandRouter router,
        InteractiveChatRunner interactive,
        CliSettings settings,
        ILogger<CliApplication> logger,
        IServiceProvider services)
    {
        _router = router;
        _interactive = interactive;
        _settings = settings;
        _logger = logger;
        _services = services;
    }

    /// <summary>
    /// Выполняет CLI-хост и возвращает код завершения процесса.
    /// </summary>
    /// <param name="invocation">Разобранный вызов CLI.</param>
    /// <param name="cancellationToken">Токен отмены (Ctrl+C).</param>
    public async Task<int> RunAsync (CliInvocation invocation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (invocation);

        try
        {
            switch (invocation.Action)
            {
                case CliAction.Help:
                    WriteHelp ();
                    return 0;

                case CliAction.Version:
                    WriteVersion ();
                    return 0;

                case CliAction.Command:
                    using (CancellationTokenSource commandCts =
                        CancellationTokenSource.CreateLinkedTokenSource (cancellationToken))
                    {
                        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
                        {
                            eventArgs.Cancel = true;
                            commandCts.Cancel ();
                        };

                        Console.CancelKeyPress += cancelHandler;

                        try
                        {
                            return await RunCommandAsync (invocation, commandCts.Token)
                                .ConfigureAwait (false);
                        }
                        finally
                        {
                            Console.CancelKeyPress -= cancelHandler;
                        }
                    }

                case CliAction.Interactive:
                    if (_settings.NonInteractive)
                    {
                        CliOutput.WriteUsageError (
                            "Интерактивный режим запрещён опцией --non-interactive. Укажите команду.",
                            _settings.Json);
                        return 2;
                    }

                    return _interactive.Run (cancellationToken);

                default:
                    throw new InvalidOperationException ($"Неизвестное действие CLI: {invocation.Action}.");
            }
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception exception)
        {
            _logger.LogError (exception, "Необработанная ошибка CLI.");
            CliOutput.WriteExecutionError ($"Ошибка: {exception.Message}", _settings.Json);
            return 1;
        }
    }

    private async Task<int> RunCommandAsync (
        CliInvocation invocation,
        CancellationToken cancellationToken)
    {
        if (!_settings.Json)
        {
            CliCommandContext context = new (
                Console.Out,
                Console.Error,
                _services,
                invocation.Arguments);

            return await _router
                .RunAsync (invocation.CommandName!, invocation.Arguments, context, cancellationToken)
                .ConfigureAwait (false);
        }

        using StringWriter output = new ();
        using StringWriter error = new ();

        CliCommandContext jsonContext = new (
            output,
            error,
            _services,
            invocation.Arguments);

        int exitCode = await _router
            .RunAsync (invocation.CommandName!, invocation.Arguments, jsonContext, cancellationToken)
            .ConfigureAwait (false);

        ICliCommand? command = _router.Find (invocation.CommandName!);
        object? data = (command as ICliCommandJsonResult)?.JsonResult;

        CliOutput.WriteJson (new
        {
            ok = exitCode == 0,
            command = invocation.CommandName,
            exitCode,
            output = output.ToString ().TrimEnd (),
            error = error.ToString ().TrimEnd (),
            data
        });

        return exitCode;
    }

    private static string CurrentVersion ()
    {
        Assembly assembly = typeof (CliApplication).Assembly;

        string? informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute> ()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace (informational))
        {
            return informational;
        }

        return assembly.GetName ().Version?.ToString () ?? "0.0.0";
    }

    private void WriteVersion ()
    {
        string version = CurrentVersion ();

        if (_settings.Json)
        {
            CliOutput.WriteJson (new { ok = true, command = "version", exitCode = 0, output = version, error = "", data = new { version }, version });
            return;
        }

        Console.Out.WriteLine ($"anya-assistant CLI {version}");
    }

    private void WriteHelp ()
    {
        string[] usage =
        [
            "anya-assistant [опции]                 запустить интерактивный чат",
            "anya-assistant [опции] chat            запустить интерактивный чат",
            "anya-assistant [опции] help            показать эту справку",
            "anya-assistant [опции] version         показать версию",
            "anya-assistant [опции] <команда> [аргументы]"
        ];

        if (_settings.Json)
        {
            List<object> commands =
            [
                new { name = "chat", description = "интерактивный чат" },
                new { name = "help", description = "показать эту справку" },
                new { name = "version", description = "показать версию" }
            ];

            commands.AddRange (_router.Commands.Select (command => new
            {
                name = command.Name,
                description = command.Description
            }));

            List<object> options = CliOptionCatalog.All.Select (option => (object)new
            {
                name = option.Name,
                aliases = option.Aliases,
                description = option.Description
            }).ToList ();

            options.Add (new
            {
                name = CliOptionCatalog.EndOfOptionsName,
                aliases = Array.Empty<string> (),
                description = CliOptionCatalog.EndOfOptionsDescription
            });

            CliOutput.WriteJson (new
            {
                ok = true,
                usage,
                commands,
                options
            });

            return;
        }

        Console.Out.WriteLine ("Использование:");

        foreach (string line in usage)
        {
            Console.Out.WriteLine ($"  {line}");
        }

        Console.Out.WriteLine ();
        Console.Out.WriteLine ("Команды:");
        Console.Out.WriteLine ("  chat      интерактивный чат");
        Console.Out.WriteLine ("  help      показать эту справку");
        Console.Out.WriteLine ("  version   показать версию");

        foreach (ICliCommand command in _router.Commands)
        {
            Console.Out.WriteLine ($"  {command.Name}  {command.Description}");
        }

        Console.Out.WriteLine ();
        Console.Out.WriteLine ("Опции:");

        foreach (CliOptionDescriptor option in CliOptionCatalog.All)
        {
            Console.Out.WriteLine (FormatOption (option));
        }

        Console.Out.WriteLine (FormatHelpLine (
            CliOptionCatalog.EndOfOptionsName,
            CliOptionCatalog.EndOfOptionsDescription));
    }

    private static string FormatOption (CliOptionDescriptor descriptor)
    {
        string names = descriptor.Aliases.Count == 0
            ? descriptor.Name
            : $"{string.Join (", ", descriptor.Aliases)}, {descriptor.Name}";

        if (descriptor.AllowsArguments)
        {
            names += $" {ValueHint (descriptor)}";
        }

        return FormatHelpLine (names, descriptor.Description);
    }

    private static string FormatHelpLine (string names, string description)
    {
        string prefix = $"  {names}";

        return prefix.Length >= 36
            ? $"{prefix}  {description}"
            : $"{prefix.PadRight (36)}{description}";
    }

    private static string ValueHint (CliOptionDescriptor descriptor)
        => descriptor.Name switch
        {
            "--config" or "--data-dir" => "<path>",
            "--log-level" => "<trace|debug|info|warn|error>",
            _ => "<value>"
        };
}
