// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Runtime;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class HistoryTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public HistoryTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    private StudioSession Open(bool? saveHistory = null) =>
        new(_temp.FullName, catalog: new EmptyCatalog(), saveHistory: saveHistory, secrets: new EmptySecretStore());

    [Fact]
    public async Task SearchPaginatesSavedChatsAndPinsSurviveRestart()
    {
        using (var session = Open())
        {
            for (int index = 1; index <= 3; index++)
            {
                await session.Ask($"/chat Чат {index}", Deny, default);
                await session.Ask($"поиск {index}", Deny, default);
            }

            var first = session.SearchHistory("поиск", 0);
            Assert.Equal(3, first.Count);
            Assert.Equal("Чат 3", first[0].Chat);
            Assert.Equal("Чат 1", first[^1].Chat);
            Assert.Equal("Чат 1", Assert.Single(session.SearchHistory("поиск", 2)).Chat);
            Assert.Equal(2, session.SearchHistory("поиск", 1).Count);
            Assert.Empty(session.SearchHistory("поиск", 10));

            session.PinChat("Чат 2", true);
            Assert.Equal("Чат 2", Assert.Single(session.Pins));
            Assert.Equal("поиск 3", Assert.Single(session.EarlierTurns(0)).Question);
            Assert.Empty(session.EarlierTurns(10));
        }
        using var next = Open();
        Assert.Equal("Чат 2", Assert.Single(next.Pins));
        next.PinChat("Чат 2", false);
        Assert.Empty(next.Pins);
    }

    [Fact]
    public async Task SearchIncludesUnsavedDefaultChatFromMemory()
    {
        using var session = Open(saveHistory: false);
        await session.Ask("уникальный вопрос", Deny, default);
        var found = Assert.Single(session.SearchHistory("уникальный", 0));
        Assert.Equal(StudioSession.DefaultChat, found.Chat);
        Assert.Contains("уникальный", found.Preview);

        session.DeleteHistory(StudioSession.DefaultChat);
        Assert.Empty(session.SearchHistory("уникальный", 0));
    }

    [Fact]
    public async Task DeleteHistoryRemovesChatsMemoryPinsAndResetsCurrentChat()
    {
        using var session = Open(saveHistory: true);
        await session.Ask("привет", Deny, default);
        await session.Ask("/chat Работа", Deny, default);
        await session.Ask("задача", Deny, default);
        session.PinChat(StudioSession.DefaultChat, true);
        session.PinChat("Работа", true);

        session.DeleteHistory("Работа");
        Assert.Equal(StudioSession.DefaultChat, session.User.Chat);
        Assert.DoesNotContain("Работа", session.Pins);
        Assert.Contains(StudioSession.DefaultChat, session.Pins);
        Assert.DoesNotContain(session.SearchHistory("", 0), row => row.Chat == "Работа");
        Assert.Contains(session.History, turn => turn.Question == "привет");

        session.DeleteHistory(StudioSession.DefaultChat);
        Assert.Empty(session.SearchHistory("", 0));
        Assert.DoesNotContain(StudioSession.DefaultChat, session.Pins);

        await session.Ask("/chat Второй", Deny, default);
        await session.Ask("временное", Deny, default);
        session.PinChat("Второй", true);
        session.DeleteHistory(null);
        Assert.Equal(StudioSession.DefaultChat, session.User.Chat);
        Assert.Empty(session.Pins);
        Assert.Empty(session.SearchHistory("", 0));
    }

    [Fact]
    public async Task ExportHistoryWritesReadableJson()
    {
        using var session = Open(saveHistory: true);
        await session.Ask("/chat Экспорт", Deny, default);
        await session.Ask("секретный вопрос", Deny, default);

        var path = session.ExportHistory();
        Assert.True(File.Exists(path));
        Assert.Equal(Path.Combine(_temp.FullName, "Exports"), Path.GetDirectoryName(path));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var item = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("Экспорт", item.GetProperty("chat").GetString());
        Assert.Equal("секретный вопрос", item.GetProperty("question").GetString());
    }

    private static Task<bool> Deny(string _) => Task.FromResult(false);
}
