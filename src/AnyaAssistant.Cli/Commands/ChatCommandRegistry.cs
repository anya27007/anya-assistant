// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Реестр команд чата: поиск по точному имени, подсказки по префиксу и разбор ввода.
/// </summary>
internal sealed class ChatCommandRegistry
{
    /// <summary>Сколько команд максимум показывать в выпадающем меню.</summary>
    public const int MaxSuggestions = 5;

    private readonly IReadOnlyList<IChatCommand> _commands;

    /// <summary>
    /// Создаёт реестр по набору команд.
    /// </summary>
    /// <param name="commands">Команды чата.</param>
    public ChatCommandRegistry (IEnumerable<IChatCommand> commands)
    {
        ArgumentNullException.ThrowIfNull (commands);
        _commands = commands.ToList ();
    }

    /// <summary>Все зарегистрированные команды.</summary>
    public IReadOnlyList<IChatCommand> Commands => _commands;

    /// <summary>
    /// Находит команду по точному имени без учёта регистра.
    /// Принимает имя как с ведущим слэшем, так и без него.
    /// </summary>
    /// <param name="name">Имя команды, например <c>/clear</c> или <c>clear</c>.</param>
    public IChatCommand? Find (string name)
    {
        ArgumentNullException.ThrowIfNull (name);

        string normalized = Normalize (name);

        if (normalized.Length == 0)
        {
            return null;
        }

        return _commands.FirstOrDefault (
            command => command.Name.Equals (normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Возвращает не больше <see cref="MaxSuggestions"/> команд, начинающихся с префикса.
    /// Префикс задаётся вместе с ведущим слэшем; при его отсутствии слэш добавляется.
    /// </summary>
    /// <param name="prefix">Начало имени команды, например <c>/cl</c>.</param>
    public IReadOnlyList<IChatCommand> Suggest (string prefix)
    {
        ArgumentNullException.ThrowIfNull (prefix);

        string normalized = Normalize (prefix);

        if (normalized.Length == 0)
        {
            return [];
        }

        return _commands
            .Where (command => command.Name.StartsWith (normalized, StringComparison.OrdinalIgnoreCase))
            .Take (MaxSuggestions)
            .ToList ();
    }

    /// <summary>
    /// Разбирает ввод на имя команды и аргументы по первому пробелу.
    /// Неизвестная команда или пустой ввод дают <see langword="false"/> и пустые аргументы.
    /// </summary>
    /// <param name="input">Ввод пользователя.</param>
    /// <param name="command">Найденная команда или <see langword="null"/>.</param>
    /// <param name="arguments">Аргументы команды без её имени.</param>
    public bool TryParse (string input, out IChatCommand? command, out string arguments)
    {
        command = null;
        arguments = string.Empty;

        if (string.IsNullOrWhiteSpace (input))
        {
            return false;
        }

        string trimmed = input.Trim ();
        int separator = trimmed.IndexOf (' ');
        string name = separator < 0 ? trimmed : trimmed[..separator];
        string rest = separator < 0 ? string.Empty : trimmed[(separator + 1)..].Trim ();

        command = Find (name);

        if (command is null)
        {
            return false;
        }

        arguments = rest;
        return true;
    }

    private static string Normalize (string name)
    {
        string trimmed = name.Trim ();

        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return trimmed.StartsWith ('/') ? trimmed : $"/{trimmed}";
    }
}
