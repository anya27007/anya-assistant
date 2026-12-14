// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Описание slash-команды, которую выполняет ChatSession через backend.
/// Используется только для /help и подсказок; ввод передаётся в ChatSession целиком.
/// </summary>
internal sealed class BackendChatCommand(string name, string description) : IChatCommand
{
    public string Name { get; } = name;
    public string Description { get; } = description;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "Реализация свойства интерфейса IChatCommand.")]
    public bool HandledByBackend => true;

    public ValueTask ExecuteAsync(ChatCommandContext context, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(
            $"Команда {Name} обрабатывается ChatSession через backend и не должна выполняться локально.");
}
