// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Реестр команд чата: поиск по точному имени, подсказки по префиксу и разбор ввода.
/// </summary>
internal sealed class ChatCommandRegistry
{
    /// <summary>Сколько команд максимум показывать в выпадающем меню.</summary>
    public const int MaxSuggestions = 8;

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
    /// Возвращает команду, только если ввод начинается с неё. Команды внутри
    /// обычного текста не выполняются, чтобы вставленный текст не менял чат.
    /// </summary>
    /// <param name="input">Ввод пользователя, например <c>/help</c>.</param>
    public IReadOnlyList<IChatCommand> ExtractCommands (string input)
    {
        ArgumentNullException.ThrowIfNull (input);

        string trimmed = input.TrimStart ();

        if (trimmed.Length == 0 || trimmed[0] != '/')
        {
            return [];
        }

        int end = 0;

        while (end < trimmed.Length && !char.IsWhiteSpace (trimmed[end]))
        {
            end++;
        }

        IChatCommand? command = Find (trimmed[..end]);

        return command is null || command.HandledByBackend ? [] : [command];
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
