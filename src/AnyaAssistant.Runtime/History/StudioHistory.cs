// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace AnyaAssistant.Runtime;

public sealed partial class StudioSession
{
    private FileChatSessionStorage Storage => _services.GetRequiredService<FileChatSessionStorage>();

    public IReadOnlyList<string> Pins => _preferences.Value.Pins ?? [];

    public void PinChat(string chat, bool pinned)
    {
        ValidateChat(chat);
        var pins = Pins.Where(name => name != chat);
        _preferences.Save(_preferences.Value with { Pins = (pinned ? pins.Prepend(chat) : pins).ToArray() });
    }

    private static void ValidateChat(string chat)
    {
        if (string.IsNullOrWhiteSpace(chat) || chat.Length > 64 || chat.Any(char.IsControl))
            throw new ArgumentException("Укажите название чата от 1 до 64 символов.");
    }

    public IReadOnlyList<ChatPreview> SearchHistory(string query, int offset)
    {
        var rows = new ConversationStore(DataDirectory, null).Search(query, offset, 50,
            _session.SaveHistory ? null : DefaultChat);
        if (offset > 0 || _session.SaveHistory) return rows;
        var memory = Storage.GetStore(DefaultChat, false).Recent();
        var match = memory.LastOrDefault(t => t.Question.Contains(query, StringComparison.OrdinalIgnoreCase)
            || t.Answer.Contains(query, StringComparison.OrdinalIgnoreCase));
        if (match == null && !DefaultChat.Contains(query, StringComparison.OrdinalIgnoreCase)) return rows;
        var text = match?.Question ?? (memory.Count == 0 ? "" : memory[^1].Question);
        return [new(DefaultChat, text[..Math.Min(text.Length, 200)], default), .. rows];
    }

    public IReadOnlyList<Turn> EarlierTurns(int offset) =>
        User.Chat == DefaultChat && !_session.SaveHistory ? []
            : new ConversationStore(DataDirectory, User.Chat).Page(offset, 30);

    public void DeleteHistory(string? chat)
    {
        var store = new ConversationStore(DataDirectory, null);
        if (chat == null) store.ClearHistory();
        else
        {
            ValidateChat(chat);
            store.DeleteSession(chat);
        }
        if (chat == null || chat == DefaultChat) Storage.ForgetMemory();
        if (chat == null || chat == User.Chat)
            _session.Update(User with { Chat = DefaultChat });
        _preferences.Save(_preferences.Value with
        {
            Pins = chat == null ? [] : Pins.Where(name => name != chat).ToArray()
        });
    }

    public string ExportHistory()
    {
        var folder = Directory.CreateDirectory(Path.Combine(DataDirectory, "Exports"));
        var path = Path.Combine(folder.FullName, $"history-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.json");
        using var stream = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartArray();
        new ConversationStore(DataDirectory, null).Export(writer);
        writer.WriteEndArray();
        return path;
    }
}
