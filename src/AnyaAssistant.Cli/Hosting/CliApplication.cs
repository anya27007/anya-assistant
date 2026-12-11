// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Точка входа CLI-хоста: разбор аргументов, справка, версия, одна команда
/// или интерактивный чат.
/// </summary>
internal sealed class CliApplication
{
    private const string RedirectedMessage =
        "Интерактивный режим недоступен: stdin/stdout перенаправлены. Используйте --help или одну из команд.";

    private readonly CliArgumentParser _parser;
    private readonly CliCommandRouter _router;
    private readonly InteractiveChatRunner _interactive;
    private readonly ILogger<CliApplication> _logger;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Создаёт CLI-хост.
    /// </summary>
    /// <param name="parser">Разборщик аргументов.</param>
    /// <param name="router">Маршрутизатор CLI-команд.</param>
    /// <param name="interactive">Запуск интерактивного чата.</param>
    /// <param name="logger">Логгер CLI-хоста.</param>
    /// <param name="services">Провайдер прикладных сервисов для команд.</param>
    public CliApplication (
        CliArgumentParser parser,
        CliCommandRouter router,
        InteractiveChatRunner interactive,
        ILogger<CliApplication> logger,
        IServiceProvider services)
    {
        _parser = parser;
        _router = router;
        _interactive = interactive;
        _logger = logger;
        _services = services;
    }

    /// <summary>
    /// Выполняет CLI-хост и возвращает код завершения процесса.
    /// </summary>
    /// <param name="args">Аргументы командной строки без имени исполняемого файла.</param>
    /// <param name="cancellationToken">Токен отмены (Ctrl+C).</param>
    public async Task<int> RunAsync (string[] args, CancellationToken cancellationToken)
    {
        try
        {
            if (!_parser.TryParse (args, out CliInvocation? invocation, out string? error)
                || invocation is null)
            {
                Console.Error.WriteLine (error ?? "Некорректные аргументы.");
                Console.Error.WriteLine ("См. --help.");
                return 2;
            }

            switch (invocation.Action)
            {
                case CliAction.Help:
                    WriteHelp ();
                    return 0;

                case CliAction.Version:
                    WriteVersion ();
                    return 0;

                case CliAction.Command:
                    CliCommandContext context = new (
                        Console.Out,
                        Console.Error,
                        _services,
                        invocation.Arguments);

                    return await _router
                        .RunAsync (invocation.CommandName!, invocation.Arguments, context, cancellationToken)
                        .ConfigureAwait (false);

                case CliAction.Interactive:
                    if (Console.IsInputRedirected || Console.IsOutputRedirected)
                    {
                        Console.Error.WriteLine (RedirectedMessage);
                        return 1;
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
            Console.Error.WriteLine ($"Ошибка: {exception.Message}");
            return 1;
        }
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
        => Console.Out.WriteLine ($"anya-assistant CLI {CurrentVersion ()}");

    private void WriteHelp ()
    {
        Console.Out.WriteLine ("Использование:");
        Console.Out.WriteLine ("  anya-assistant                 запустить интерактивный чат");
        Console.Out.WriteLine ("  anya-assistant chat            запустить интерактивный чат");
        Console.Out.WriteLine ("  anya-assistant help            показать эту справку");
        Console.Out.WriteLine ("  anya-assistant version         показать версию");
        Console.Out.WriteLine ("  anya-assistant <команда> [аргументы]");
        Console.Out.WriteLine ();
        Console.Out.WriteLine ("Команды:");
        Console.Out.WriteLine ("  chat      интерактивный чат");
        Console.Out.WriteLine ("  help      показать эту справку");
        Console.Out.WriteLine ("  version   показать версию");

        foreach (ICliCommand command in _router.Commands)
        {
            Console.Out.WriteLine ($"  {command.Name}  {command.Description}");
        }
    }

}
