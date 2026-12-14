// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Chat;

/// <summary>
/// История чата в памяти процесса. Используется, когда сохранять открытый текст
/// на диск нельзя: диалог продолжается, аудит по-прежнему уходит в общий журнал.
/// </summary>
public sealed class MemoryConversationStore(IConversationStore audit) : IConversationStore
{
    private const int Limit = 8;
    private readonly List<Turn> _turns = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<Turn> Recent()
    {
        lock (_lock) return _turns.TakeLast(Limit).ToArray();
    }

    public void Save(string question, string answer)
    {
        lock (_lock)
        {
            _turns.Add(new Turn(question, answer));
            if (_turns.Count > Limit) _turns.RemoveRange(0, _turns.Count - Limit);
        }
    }

    public void Audit(string tool, string status) => audit.Audit(tool, status);
}
