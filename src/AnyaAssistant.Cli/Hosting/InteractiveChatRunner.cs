// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Ui;

using Microsoft.Extensions.Logging;

using Terminal.Gui.App;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Запуск интерактивного чата в Terminal.Gui.
/// </summary>
internal sealed class InteractiveChatRunner
{
    private const string RedirectedMessage =
        "Интерактивный режим недоступен: stdin/stdout перенаправлены. Используйте --help или одну из команд.";

    private readonly ChatCommandRegistry _commands;
    private readonly ILogger<InteractiveChatRunner> _logger;

    /// <summary>
    /// Создаёт запускатор интерактивного режима.
    /// </summary>
    /// <param name="commands">Команды чата.</param>
    /// <param name="logger">Логгер.</param>
    public InteractiveChatRunner (ChatCommandRegistry commands, ILogger<InteractiveChatRunner> logger)
    {
        _commands = commands;
        _logger = logger;
    }

    /// <summary>
    /// Открывает TUI чата и возвращает код завершения.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены.</param>
    public int Run (CancellationToken cancellationToken)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine (RedirectedMessage);
            return 1;
        }

        cancellationToken.ThrowIfCancellationRequested ();

        _logger.LogInformation ("Запуск интерактивного режима чата.");

        using IApplication app = Application.Create ();
        app.Init ();

        using ChatWindow window = new (app, _commands);
        app.Run (window);

        return 0;
    }
}
