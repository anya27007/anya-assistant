using AnyaAssistant.Abstractions.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace AnyaAssistant.Infrastructure.Persistence;

public sealed class ConversationStore(string directory, string? session) : IConversationStore
{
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
        db.Database.EnsureCreated();
        return db;
    }

    public string[] ChatNames()
    {
        using var db = Open();
        return db.Entries.Where(e => e.Session != null && e.Tool == null).GroupBy(e => e.Session)
            .OrderByDescending(g => g.Max(e => e.Id)).Take(50).Select(g => g.Key!).ToArray();
    }

    public IReadOnlyList<Turn> Recent()
    {
        if (string.IsNullOrWhiteSpace(session)) return [];
        using var db = Open();
        return db.Entries.Where(e => e.Session == session && e.Tool == null)
            .OrderByDescending(e => e.Id).Take(8)
            .Select(e => new Turn(e.Question, e.Answer)).ToArray().Reverse().ToArray();
    }

    public void Save(string question, string answer)
    {
        if (string.IsNullOrWhiteSpace(session)) return;
        using var db = Open();
        db.Add(new Entry
        {
            Session = session,
            Question = question[..Math.Min(question.Length, 4096)],
            Answer = answer[..Math.Min(answer.Length, 4096)]
        });
        db.SaveChanges();
    }

    public void Audit(string tool, string status)
    {
        using var db = Open();
        db.Add(new Entry { Session = session, Tool = tool, Status = status });
        db.SaveChanges();
    }
}
