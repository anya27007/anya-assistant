// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Input;

/// <summary>
/// Разбирает аргументы командной строки в <see cref="CliInvocation"/>.
/// Глобальные опции распознаются в любом месте строки и удаляются из
/// аргументов команды; всё после <c>--</c> передаётся без изменений.
/// </summary>
internal sealed class CliArgumentParser
{
    /// <summary>Максимальное количество аргументов командной строки.</summary>
    public const int MaxArguments = 1024;

    /// <summary>Максимальная длина одного аргумента в символах.</summary>
    public const int MaxArgumentLength = 25000;

    private static readonly string[] EmptyArguments = [];

    /// <summary>
    /// Разбирает аргументы командной строки.
    /// </summary>
    /// <param name="args">Аргументы без имени исполняемого файла.</param>
    /// <returns>Результат разбора и распознанные глобальные опции.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Экземплярный API парсера, используется хостами через DI.")]
    public CliParseResult Parse (IReadOnlyList<string> args)
    {
        CliOptions options = new ();

        if (args is null)
        {
            return Fail ("Аргументы не заданы.", options);
        }

        if (args.Count > MaxArguments)
        {
            return Fail ($"Слишком много аргументов: максимум {MaxArguments}.", options);
        }

        foreach (string argument in args)
        {
            if (argument is null)
            {
                return Fail ("Аргумент не может быть пустым.", options);
            }

            if (argument.Length > MaxArgumentLength)
            {
                return Fail ($"Аргумент длиннее {MaxArgumentLength} символов.", options);
            }
        }

        List<string> positional = [];
        string? firstError = null;
        bool endOfOptions = false;

        for (int index = 0; index < args.Count; index++)
        {
            string token = args[index];

            if (endOfOptions)
            {
                positional.Add (token);
                continue;
            }

            if (token == CliOptionCatalog.EndOfOptionsName)
            {
                endOfOptions = true;
                continue;
            }

            if (token.StartsWith ('-'))
            {
                CliOptionDescriptor? descriptor = CliOptionCatalog.Find (token);

                if (descriptor is null)
                {
                    if (positional.Count > 0 && positional[0] == "ask" && !token.StartsWith ("--"))
                    {
                        positional.Add (token);
                        continue;
                    }
                    firstError ??= $"Неизвестная опция: {token}. См. --help.";
                    continue;
                }

                string? value = null;

                if (descriptor.AllowsArguments)
                {
                    string? next = index + 1 < args.Count ? args[index + 1] : null;

                    if (next is null
                        || string.IsNullOrWhiteSpace (next)
                        || next == CliOptionCatalog.EndOfOptionsName
                        || CliOptionCatalog.Find (next) is not null)
                    {
                        firstError ??= $"Опция {token} требует значение.";
                        continue;
                    }

                    value = next;
                    index++;
                }

                string? actionError = descriptor.Action (options, value);

                if (actionError is not null)
                {
                    firstError ??= actionError;
                }

                continue;
            }

            positional.Add (token);
        }

        if (firstError is not null)
        {
            return Fail (firstError, options);
        }

        if (options.RequestedAction is not null)
        {
            if (positional.Count > 0)
            {
                return Fail ("Опции --help и --version не принимают аргументов.", options);
            }

            return new CliParseResult (
                new CliInvocation (options.RequestedAction.Value, null, EmptyArguments, options),
                null,
                options);
        }

        if (positional.Count == 0)
        {
            return new CliParseResult (
                new CliInvocation (CliAction.Interactive, null, EmptyArguments, options),
                null,
                options);
        }

        string first = positional[0];

        if (string.IsNullOrWhiteSpace (first))
        {
            return Fail ("Первый аргумент пустой.", options);
        }

        string[] rest = positional.Count > 1
            ? positional.Skip (1).ToArray ()
            : EmptyArguments;

        switch (first)
        {
            case "chat":
                if (rest.Length > 0)
                {
                    return Fail ("Команда chat не принимает аргументов.", options);
                }

                return new CliParseResult (
                    new CliInvocation (CliAction.Interactive, null, EmptyArguments, options),
                    null,
                    options);

            case "help":
                if (rest.Length > 0)
                {
                    return Fail ("Команда help не принимает аргументов.", options);
                }

                return new CliParseResult (
                    new CliInvocation (CliAction.Help, null, EmptyArguments, options),
                    null,
                    options);

            case "version":
                if (rest.Length > 0)
                {
                    return Fail ("Команда version не принимает аргументов.", options);
                }

                return new CliParseResult (
                    new CliInvocation (CliAction.Version, null, EmptyArguments, options),
                    null,
                    options);
        }

        return new CliParseResult (
            new CliInvocation (CliAction.Command, first, rest, options),
            null,
            options);
    }

    private static CliParseResult Fail (string error, CliOptions options)
        => new (null, error, options);
}
