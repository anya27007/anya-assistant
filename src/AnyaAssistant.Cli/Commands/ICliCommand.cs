// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Асинхронная CLI-команда, выполняемая в однокомандном (one-shot) режиме.
/// </summary>
internal interface ICliCommand
{
    /// <summary>Имя команды, например <c>run</c>.</summary>
    string Name { get; }

    /// <summary>Короткое описание для справки.</summary>
    string Description { get; }

    /// <summary>
    /// Выполняет команду и возвращает код завершения процесса.
    /// </summary>
    /// <param name="context">Контекст выполнения.</param>
    /// <param name="cancellationToken">Токен отмены (Ctrl+C или shutdown).</param>
    ValueTask<int> ExecuteAsync (CliCommandContext context, CancellationToken cancellationToken);
}
