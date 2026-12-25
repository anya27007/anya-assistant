// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Application.Agent;

/// <summary>
/// Состояние безопасности на время работы сессии: чтение локальных данных
/// повышает риск последующих сетевых вызовов, даже если агент или модель сменились.
/// </summary>
public sealed class SessionSecurityState
{
    private int _localContentRead;

    internal bool LocalContentRead => Volatile.Read(ref _localContentRead) != 0;

    internal void MarkLocalContentRead() => Volatile.Write(ref _localContentRead, 1);
}
