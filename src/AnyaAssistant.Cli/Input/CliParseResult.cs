// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Input;

/// <summary>
/// Результат разбора аргументов: вызов, ошибка использования и распознанные
/// глобальные опции (нужны, чтобы оформить ошибку в JSON при <c>--json</c>).
/// </summary>
/// <param name="Invocation">Вызов при успехе.</param>
/// <param name="Error">Текст ошибки использования при неудаче.</param>
/// <param name="Options">Распознанные глобальные опции.</param>
internal sealed record CliParseResult (
    CliInvocation? Invocation,
    string? Error,
    CliOptions Options)
{
    /// <summary><see langword="true"/>, если аргументы корректны.</summary>
    public bool IsSuccess => Invocation is not null && Error is null;
}
