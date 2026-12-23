// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Infrastructure.Persistence;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Хранилище сессии в каталоге данных: profile.json, SQLite-журнал и история по чатам.
/// Открытая история чата по умолчанию при выключенном флаге держится только в памяти.
/// </summary>
public sealed class FileChatSessionStorage(string directory) : IChatSessionStorage
{
    private readonly string _directory = Path.GetFullPath(directory);
    private readonly string _profilePath = Path.Combine(Path.GetFullPath(directory), "profile.json");
    private readonly Dictionary<string, MemoryConversationStore> _memory = new(StringComparer.Ordinal);
    private readonly Lock _memoryGate = new();

    public Profile LoadProfile()
    {
        Directory.CreateDirectory(_directory);
        if (!File.Exists(_profilePath)) return new Profile();
        return JsonSerializer.Deserialize<Profile>(File.ReadAllText(_profilePath)) ?? new Profile();
    }

    public void SaveProfile(Profile profile)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(_profilePath + ".tmp", JsonSerializer.Serialize(profile));
        File.Move(_profilePath + ".tmp", _profilePath, true);
    }

    public string[] ChatNames() => new ConversationStore(_directory, ChatSession.DefaultChat).ChatNames();

    public void ForgetMemory()
    {
        lock (_memoryGate) _memory.Clear();
    }

    public IConversationStore GetStore(string chat, bool persist)
    {
        if (persist) return new ConversationStore(_directory, chat);

        lock (_memoryGate)
        {
            if (!_memory.TryGetValue(chat, out var store))
            {
                if (_memory.Count >= 20) _memory.Remove(_memory.Keys.First());
                _memory[chat] = store = new MemoryConversationStore(new ConversationStore(_directory, chat));
            }

            return store;
        }
    }
}
