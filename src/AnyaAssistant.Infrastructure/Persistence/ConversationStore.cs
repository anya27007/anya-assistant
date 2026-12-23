// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

using AnyaAssistant.Abstractions.Interfaces;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AnyaAssistant.Infrastructure.Persistence;

public sealed record ChatPreview(string Chat, string Preview, DateTime At);

public sealed class ConversationStore(string directory, string? session) : IConversationStore
{
    /// <summary>Текущая версия схемы базы истории в <c>PRAGMA user_version</c>.</summary>
    public const int CurrentSchemaVersion = 1;

    // Точка расширения: новые версии схемы добавляются сюда по возрастанию.
    private static readonly (int Version, Action<SqliteConnection, SqliteTransaction> Apply)[] Migrations =
    [
        (1, CreateInitialSchema)
    ];

    private sealed class Entry
    {
        public long Id { get; set; }
        public DateTime At { get; set; } = DateTime.UtcNow;
        public string? Session { get; set; }
        public string? Tool { get; set; }
        public string? Status { get; set; }
        public string Question { get; set; } = "";
        public string Answer { get; set; } = "";
    }

    private sealed class History(string path) : DbContext
    {
        public DbSet<Entry> Entries => Set<Entry>();
        protected override void OnConfiguring(DbContextOptionsBuilder options) =>
            options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
    }

    private History Open()
    {
        Directory.CreateDirectory(directory);
        var db = new History(Path.Combine(directory, "anya-history.db"));

        try
        {
            Migrate(db);
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private static void Migrate(History db)
    {
        db.Database.OpenConnection();

        try
        {
            SqliteConnection connection = (SqliteConnection)db.Database.GetDbConnection();
            long version = ReadUserVersion(connection);

            if (version > CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    $"Не удалось открыть базу истории: версия схемы {version} новее "
                    + $"поддерживаемой ({CurrentSchemaVersion}). Обновите приложение "
                    + "или укажите другой каталог данных.");
            }

            foreach ((int targetVersion, Action<SqliteConnection, SqliteTransaction> apply) in Migrations)
            {
                if (targetVersion <= version)
                {
                    continue;
                }

                using SqliteTransaction transaction = connection.BeginTransaction();
                apply(connection, transaction);
                SetUserVersion(connection, transaction, targetVersion);
                transaction.Commit();
                version = targetVersion;
            }

            if (version < CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    $"Не удалось обновить базу истории: нет миграции до версии схемы "
                    + $"{CurrentSchemaVersion}.");
            }
        }
        finally
        {
            db.Database.CloseConnection();
        }
    }

    private static long ReadUserVersion(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void SetUserVersion(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int version)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA user_version = {version.ToString(CultureInfo.InvariantCulture)}";
        command.ExecuteNonQuery();
    }

    private static void CreateInitialSchema(SqliteConnection connection, SqliteTransaction transaction)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS "Entries" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Entries" PRIMARY KEY AUTOINCREMENT,
                "At" TEXT NOT NULL,
                "Session" TEXT NULL,
                "Tool" TEXT NULL,
                "Status" TEXT NULL,
                "Question" TEXT NOT NULL,
                "Answer" TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    public string[] ChatNames()
    {
        using var db = Open();
        return db.Entries.Where(e => e.Session != null && e.Tool == null).GroupBy(e => e.Session)
            .OrderByDescending(g => g.Max(e => e.Id)).Take(50).Select(g => g.Key!).ToArray();
    }

    public IReadOnlyList<Turn> Recent()
        => Page(0, 8);

    public IReadOnlyList<Turn> Page(int offset, int count)
    {
        if (string.IsNullOrWhiteSpace(session)) return [];
        using var db = Open();
        return db.Entries.Where(e => e.Session == session && e.Tool == null)
            .OrderByDescending(e => e.Id).Skip(offset).Take(count)
            .Select(e => new Turn(e.Question, e.Answer)).ToArray().Reverse().ToArray();
    }

    public IReadOnlyList<ChatPreview> Search(string query, int offset, int count, string? exclude)
    {
        using var db = Open();
        db.Database.OpenConnection();
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        // SQLite LIKE не различает регистр только для ASCII. Поиск должен работать и на русском.
        connection.CreateFunction("matches", (string value) =>
            value.Contains(query, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Session, substr(CASE WHEN $query <> '' AND matches(Answer) AND NOT matches(Question)
                THEN Answer ELSE Question END, 1, 200), At
            FROM Entries WHERE Id IN (
                SELECT MAX(Id) FROM Entries
                WHERE Tool IS NULL AND Session IS NOT NULL AND Session IS NOT $exclude
                  AND ($query = '' OR matches(Session) OR matches(Question) OR matches(Answer))
                GROUP BY Session ORDER BY MAX(Id) DESC LIMIT $count OFFSET $offset
            ) ORDER BY Id DESC
            """;
        command.Parameters.AddWithValue("$query", query);
        command.Parameters.AddWithValue("$exclude", (object?)exclude ?? DBNull.Value);
        command.Parameters.AddWithValue("$count", count);
        command.Parameters.AddWithValue("$offset", offset);
        using var reader = command.ExecuteReader();
        var chats = new List<ChatPreview>();
        while (reader.Read())
            chats.Add(new ChatPreview(reader.GetString(0), reader.GetString(1),
                DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc)));
        return chats;
    }

    public void Export(System.Text.Json.Utf8JsonWriter writer)
    {
        using var db = Open();
        foreach (var item in db.Entries.AsNoTracking().Where(e => e.Session != null && e.Tool == null)
                     .OrderBy(e => e.Id).AsEnumerable())
        {
            writer.WriteStartObject();
            writer.WriteString("chat", item.Session);
            writer.WriteString("at", DateTime.SpecifyKind(item.At, DateTimeKind.Utc));
            writer.WriteString("question", item.Question);
            writer.WriteString("answer", item.Answer);
            writer.WriteEndObject();
        }
    }

    public int ClearHistory()
    {
        using var db = Open();
        return db.Entries.Where(e => e.Session != null && e.Tool == null).ExecuteDelete();
    }

    public void Save(string question, string answer)
    {
        if (string.IsNullOrWhiteSpace(session)) return;
        using var db = Open();
        db.Add(new Entry
        {
            Session = session,
            Question = question[..Math.Min(question.Length, 4096)],
            Answer = answer
        });
        db.SaveChanges();
    }

    public void Audit(string tool, string status)
    {
        using var db = Open();
        db.Add(new Entry { Session = session, Tool = tool, Status = status });
        db.SaveChanges();
    }

    /// <summary>Удаляет открытую историю указанного чата, не затрагивая аудит других.</summary>
    public int DeleteSession(string session)
    {
        if (string.IsNullOrWhiteSpace(session)) return 0;
        using var db = Open();
        return db.Entries.Where(e => e.Session == session && e.Tool == null).ExecuteDelete();
    }
}
