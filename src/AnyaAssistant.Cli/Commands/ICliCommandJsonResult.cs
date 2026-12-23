// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Необязательный структурированный результат one-shot команды для JSON-режима.
/// </summary>
internal interface ICliCommandJsonResult
{
    /// <summary>Данные, которые нужно добавить в JSON-конверт CLI.</summary>
    object? JsonResult { get; }
}
