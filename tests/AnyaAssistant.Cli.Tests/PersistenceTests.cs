// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Infrastructure.Persistence;

using Microsoft.Data.Sqlite;

namespace AnyaAssistant.Cli.Tests;
public sealed class PersistenceTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory ();
    public void Dispose () => _temp.Delete (recursive: true);

    private string DatabasePath => Path.Combine (_temp.FullName, "anya-history.db");

    private static SqliteConnection Connect (string path) =>
        new (new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString ());

    [Fact]
    public void NewStore_WritesSchemaVersionAndPersistsHistoryAndAudit ()
    {
        ConversationStore store = new (_temp.FullName, "first");
        store.Save ("вопрос", "ответ");
        store.Audit ("test.tool", "Executed");

        using (SqliteConnection connection = Connect (DatabasePath))
        {
            connection.Open ();
            using SqliteCommand version = connection.CreateCommand ();
            version.CommandText = "PRAGMA user_version";
            Assert.Equal (1L, Convert.ToInt64 (version.ExecuteScalar ()));

            using SqliteCommand audit = connection.CreateCommand ();
            audit.CommandText = "SELECT COUNT(*) FROM Entries WHERE Tool = 'test.tool' AND Status = 'Executed'";
            Assert.Equal (1L, Convert.ToInt64 (audit.ExecuteScalar ()));
        }

        ConversationStore reopened = new (_temp.FullName, "first");
        Assert.Equal ("вопрос", reopened.Recent ().Single ().Question);
        Assert.Equal ("ответ", reopened.Recent ().Single ().Answer);
        Assert.Equal (1, reopened.ChatNames ().Length);
    }

    [Fact]
    public void LegacyVersionZeroDatabase_IsUpgradedAndKeepsData ()
    {
        using (SqliteConnection connection = Connect (DatabasePath))
        {
            connection.Open ();
            using SqliteCommand create = connection.CreateCommand ();
            create.CommandText = """
                CREATE TABLE "Entries" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Entries" PRIMARY KEY AUTOINCREMENT,
                    "At" TEXT NOT NULL,
                    "Session" TEXT NULL,
                    "Tool" TEXT NULL,
                    "Status" TEXT NULL,
                    "Question" TEXT NOT NULL,
                    "Answer" TEXT NOT NULL
                );
                INSERT INTO "Entries" ("At", "Session", "Question", "Answer")
                VALUES ('2026-01-01T00:00:00Z', 'legacy', 'старый вопрос', 'старый ответ');
                """;
            create.ExecuteNonQuery ();
        }

        ConversationStore store = new (_temp.FullName, "legacy");
        Assert.Equal ("старый вопрос", store.Recent ().Single ().Question);

        using SqliteConnection upgraded = Connect (DatabasePath);
        upgraded.Open ();
        using SqliteCommand version = upgraded.CreateCommand ();
        version.CommandText = "PRAGMA user_version";
        Assert.Equal (1L, Convert.ToInt64 (version.ExecuteScalar ()));
    }

    [Fact]
    public void DeleteSession_RemovesOnlyConversationRowsOfThatChat ()
    {
        ConversationStore store = new (_temp.FullName, "Основной");
        store.Save ("старый вопрос", "старый ответ");
        store.Audit ("test.tool", "Executed");
        new ConversationStore (_temp.FullName, "Работа").Save ("деловой вопрос", "деловой ответ");

        int removed = store.DeleteSession ("Основной");

        Assert.Equal (1, removed);
        Assert.Empty (store.Recent ());
        Assert.Empty (new ConversationStore (_temp.FullName, "Основной").Recent ());
        Assert.Equal ("деловой вопрос", new ConversationStore (_temp.FullName, "Работа").Recent ().Single ().Question);
    }

    [Fact]
    public void LegacyMigration_CopiesHistoryAndPurgesDefaultChatUnlessSavingHistory ()
    {
        DirectoryInfo legacy = Directory.CreateDirectory (Path.Combine (_temp.FullName, "AnyaStudio"));
        DirectoryInfo target = Directory.CreateDirectory (Path.Combine (_temp.FullName, "AnyaAssistant"));
        ConversationStore oldStore = new (legacy.FullName, "Основной");
        oldStore.Save ("секрет из прошлого", "ответ");
        new ConversationStore (legacy.FullName, "Работа").Save ("рабочий вопрос", "рабочий ответ");

        bool migrated = AnyaAssistant.Runtime.LegacyDataMigration.Migrate (
            target.FullName, target.FullName, legacy.FullName, saveHistory: false);

        Assert.True (migrated);
        ConversationStore migratedStore = new (target.FullName, "Работа");
        Assert.Equal ("рабочий вопрос", migratedStore.Recent ().Single ().Question);
        Assert.Empty (new ConversationStore (target.FullName, "Основной").Recent ());
        Assert.Equal ("секрет из прошлого", oldStore.Recent ().Single ().Question);
    }

    [Fact]
    public void LegacyMigration_DoesNotErasePreviouslySavedHistoryOnRestart ()
    {
        var legacy = _temp.CreateSubdirectory ("AnyaStudio");
        var target = _temp.CreateSubdirectory ("AnyaAssistant");
        new ConversationStore (legacy.FullName, "Основной").Save ("старый вопрос", "ответ");
        var active = new ConversationStore (target.FullName, "Основной");
        active.Save ("сохранённый вопрос", "ответ");

        Assert.False (AnyaAssistant.Runtime.LegacyDataMigration.Migrate (
            target.FullName, target.FullName, legacy.FullName, saveHistory: false));
        Assert.Equal ("сохранённый вопрос", active.Recent ().Single ().Question);
    }

    [Fact]
    public void LegacyMigration_KeepsDefaultChatWhenSavingHistoryEnabled ()
    {
        DirectoryInfo legacy = Directory.CreateDirectory (Path.Combine (_temp.FullName, "AnyaStudio"));
        DirectoryInfo target = Directory.CreateDirectory (Path.Combine (_temp.FullName, "AnyaAssistant"));
        new ConversationStore (legacy.FullName, "Основной").Save ("вопрос", "ответ");

        AnyaAssistant.Runtime.LegacyDataMigration.Migrate (
            target.FullName, target.FullName, legacy.FullName, saveHistory: true);

        Assert.Equal ("вопрос", new ConversationStore (target.FullName, "Основной").Recent ().Single ().Question);
    }

    [Fact]
    public void FutureSchemaVersion_ThrowsClearRussianError ()
    {
        using (SqliteConnection connection = Connect (DatabasePath))
        {
            connection.Open ();
            using SqliteCommand version = connection.CreateCommand ();
            version.CommandText = "PRAGMA user_version = 2";
            version.ExecuteNonQuery ();
        }

        ConversationStore store = new (_temp.FullName, "future");
        InvalidOperationException exception = Assert.Throws<InvalidOperationException> (
            () => { _ = store.Recent (); });

        Assert.Contains ("версия схемы", exception.Message);
        Assert.Contains ("2", exception.Message);
        Assert.Contains ("поддерживаемой", exception.Message);
    }
}
