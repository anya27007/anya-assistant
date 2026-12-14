// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Ui;

using Microsoft.Extensions.Logging;

using SharpConsoleUI;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Запуск интерактивного чата в SharpConsoleUI.
/// </summary>
internal sealed class InteractiveChatRunner
{
    private const string RedirectedMessage =
        "Интерактивный режим недоступен: stdin/stdout перенаправлены. Используйте --help или одну из команд.";

    private readonly ChatCommandRegistry _commands;
    private readonly CliSettings _settings;
    private readonly IChatBackend _backend;
    private readonly ILogger<InteractiveChatRunner> _logger;

    /// <summary>
    /// Создаёт запускатор интерактивного режима.
    /// </summary>
    /// <param name="commands">Команды чата.</param>
    /// <param name="settings">Настройки CLI.</param>
    /// <param name="backend">Источник ответов диалогового ядра.</param>
    /// <param name="logger">Логгер.</param>
    public InteractiveChatRunner(
        ChatCommandRegistry commands,
        CliSettings settings,
        IChatBackend backend,
        ILogger<InteractiveChatRunner> logger)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(logger);

        _commands = commands;
        _settings = settings;
        _backend = backend;
        _logger = logger;
    }

    /// <summary>
    /// Открывает SCUI чата и возвращает код завершения.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    public int Run(CancellationToken cancellationToken)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            CliOutput.WriteExecutionError(RedirectedMessage, _settings.Json);
            return 1;
        }

        cancellationToken.ThrowIfCancellationRequested();

        _logger.LogInformation("Запуск интерактивного режима чата.");

        var driverOptions = new NetConsoleDriverOptions
        {
            RenderMode = RenderMode.Buffer
        };

        var driver = new NetConsoleDriver(driverOptions);

        var windowSystem = new ConsoleWindowSystem(
            driver,
            options: new ConsoleWindowSystemOptions(
                ShowTopPanel: false,
                ShowBottomPanel: false));

        using var window = new ChatWindow(windowSystem, _commands, _backend, useColor: _settings.UseColor);

        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            // Ctrl+C отменяет текущую отправку и не закрывает чат.
            eventArgs.Cancel = true;
            window.CancelCurrentRequest();
        };

        Console.CancelKeyPress += cancelHandler;

        using var registration = cancellationToken.Register(
            () => windowSystem.Shutdown(0));

        try
        {
            window.Show();

            // SharpConsoleUI управляет собственным циклом событий.
            windowSystem.Run();

            return 0;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Интерактивный режим остановлен по запросу отмены.");
            return 0;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Ошибка интерактивного режима чата.");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
            window.Close();
        }
    }
}
