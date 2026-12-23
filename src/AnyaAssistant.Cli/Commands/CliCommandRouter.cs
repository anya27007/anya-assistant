// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Реестр CLI-команд с поиском без учёта регистра.
/// </summary>
internal sealed class CliCommandRouter
{
    private readonly IReadOnlyList<ICliCommand> _commands;

    /// <summary>
    /// Создаёт маршрутизатор по зарегистрированным командам.
    /// </summary>
    /// <param name="commands">CLI-команды.</param>
    public CliCommandRouter (IEnumerable<ICliCommand> commands)
    {
        ArgumentNullException.ThrowIfNull (commands);
        _commands = commands.ToList ();
    }

    /// <summary>Все зарегистрированные команды.</summary>
    public IReadOnlyList<ICliCommand> Commands => _commands;

    /// <summary>
    /// Находит команду по имени без учёта регистра.
    /// </summary>
    /// <param name="name">Имя команды.</param>
    public ICliCommand? Find (string name)
        => _commands.FirstOrDefault (command => command.Name.Equals (name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Выполняет команду по имени. Неизвестная команда даёт код 2.
    /// </summary>
    /// <param name="commandName">Имя команды.</param>
    /// <param name="arguments">Аргументы команды.</param>
    /// <param name="context">Контекст выполнения.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    public ValueTask<int> RunAsync (
        string commandName,
        IReadOnlyList<string> arguments,
        CliCommandContext context,
        CancellationToken cancellationToken)
    {
        ICliCommand? command = Find (commandName);

        if (command is null)
        {
            context.Error.WriteLine (
                TerminalText.Sanitize ($"Неизвестная команда: {commandName}. См. --help."));
            return ValueTask.FromResult (2);
        }

        return command.ExecuteAsync (context with { Arguments = arguments }, cancellationToken);
    }
}
