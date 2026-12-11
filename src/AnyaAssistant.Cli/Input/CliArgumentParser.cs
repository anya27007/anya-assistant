// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Input;

/// <summary>
/// Разбирает аргументы командной строки в <see cref="CliInvocation"/>.
/// </summary>
internal sealed class CliArgumentParser
{
    /// <summary>Максимальное количество аргументов командной строки.</summary>
    public const int MaxArguments = 32;

    /// <summary>Максимальная длина одного аргумента в символах.</summary>
    public const int MaxArgumentLength = 4096;

    private static readonly string[] EmptyArguments = [];

    /// <summary>
    /// Пытается разобрать аргументы командной строки.
    /// </summary>
    /// <param name="args">Аргументы без имени исполняемого файла.</param>
    /// <param name="invocation">Результат разбора при успехе.</param>
    /// <param name="error">Короткое сообщение об ошибке при неудаче.</param>
    /// <returns><see langword="true"/>, если аргументы корректны.</returns>
    public bool TryParse (IReadOnlyList<string> args, out CliInvocation? invocation, out string? error)
    {
        invocation = null;
        error = null;

        if (args is null)
        {
            error = "Аргументы не заданы.";
            return false;
        }

        if (args.Count > MaxArguments)
        {
            error = $"Слишком много аргументов: максимум {MaxArguments}.";
            return false;
        }

        foreach (string argument in args)
        {
            if (argument is null)
            {
                error = "Аргумент не может быть пустым.";
                return false;
            }

            if (argument.Length > MaxArgumentLength)
            {
                error = $"Аргумент длиннее {MaxArgumentLength} символов.";
                return false;
            }
        }

        if (args.Count == 0)
        {
            invocation = new (CliAction.Interactive, null, EmptyArguments);
            return true;
        }

        string first = args[0];

        if (string.IsNullOrWhiteSpace (first))
        {
            error = "Первый аргумент пустой.";
            return false;
        }

        IReadOnlyList<string> rest = args.Count > 1 ? args.Skip (1).ToArray () : EmptyArguments;

        switch (first)
        {
            case "chat":
                if (rest.Count > 0)
                {
                    error = "Команда chat не принимает аргументов.";
                    return false;
                }

                invocation = new (CliAction.Interactive, null, EmptyArguments);
                return true;

            case "help":
            case "--help":
            case "-h":
                if (rest.Count > 0)
                {
                    error = $"Команда {first} не принимает аргументов.";
                    return false;
                }

                invocation = new (CliAction.Help, null, EmptyArguments);
                return true;

            case "version":
            case "--version":
            case "-V":
                if (rest.Count > 0)
                {
                    error = $"Команда {first} не принимает аргументов.";
                    return false;
                }

                invocation = new (CliAction.Version, null, EmptyArguments);
                return true;
        }

        if (first.StartsWith ('-'))
        {
            error = $"Неизвестный параметр: {first}. См. --help.";
            return false;
        }

        invocation = new (CliAction.Command, first, rest);
        return true;
    }
}
