// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Chat;

/// <summary>Профиль пользователя и активный чат. Хранится одинаково во всех оболочках.</summary>
public sealed record Profile(string Name = "", string Preferences = "", string Chat = "Основной");

/// <summary>Результат вызова инструмента для отображения оболочкой.</summary>
public sealed record ChatToolResult(string ToolName, string Status, string Detail);

/// <summary>Ответ диалогового ядра оболочке: текст, действия и структурированные вызовы инструментов.</summary>
public sealed record Reply(string Text, string[] Actions, IReadOnlyList<ChatToolResult>? ToolCalls = null);

/// <summary>Инструмент записи, который умеет откатывать последнюю правку.</summary>
public interface IUndoableWriter : ITool
{
    string? UndoPath { get; }

    Task UndoAsync(CancellationToken token);
}

/// <summary>
/// Порт хранения сессии: профиль, список чатов и хранилище сообщений конкретного чата.
/// Реализация находится вне Application и не знает о бизнес-логике чата.
/// </summary>
public interface IChatSessionStorage
{
    Profile LoadProfile();

    void SaveProfile(Profile profile);

    string[] ChatNames();

    /// <summary>
    /// Возвращает хранилище сообщений чата. При <paramref name="persist"/> = false
    /// история остаётся в памяти, но аудит продолжает писаться в общий журнал.
    /// </summary>
    IConversationStore GetStore(string chat, bool persist);
}
