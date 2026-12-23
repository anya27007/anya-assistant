using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>
/// Каталог приложений из нескольких источников с кэшем.
/// Совпадения по названию: точное, по началу, по вхождению.
/// </summary>
public sealed class ApplicationCatalog : IApplicationCatalog
{
    private const int MinimumQueryLength = 2;

    private readonly IReadOnlyList<IApplicationSource> _sources;
    private readonly TimeSpan _cacheLifetime;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _syncRoot = new();

    private IReadOnlyList<Entry>? _entries;
    private DateTimeOffset _loadedAt;

    public ApplicationCatalog(
        IEnumerable<IApplicationSource> sources,
        TimeSpan? cacheLifetime = null,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _sources = sources.ToArray();
        _cacheLifetime = cacheLifetime ?? TimeSpan.FromMinutes(1);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Каталог для Windows: Program Files, ProgramData, «Пуск», реестр, системные программы.</summary>
    public static ApplicationCatalog CreateForWindows() =>
        CreateWarm();

    private static ApplicationCatalog CreateWarm()
    {
        var catalog = new ApplicationCatalog(WindowsApplicationSources.CreateDefault());
        _ = Task.Run(catalog.GetEntries);
        return catalog;
    }

    public IReadOnlyList<InstalledApplication> Find(string query, int maxResults = 5)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxResults, 1);

        var needle = ApplicationNames.NormalizeQuery(query);

        if (needle.Length < MinimumQueryLength)
        {
            return Array.Empty<InstalledApplication>();
        }

        var entries = GetEntries();

        var exact = entries.Where(e => e.Key == needle).ToArray();
        var prefix = entries.Where(e => e.Key != needle && e.Key.StartsWith(needle, StringComparison.Ordinal)).ToArray();
        var contains = entries.Where(e => e.Key != needle && !e.Key.StartsWith(needle, StringComparison.Ordinal)
                                          && e.Key.Contains(needle, StringComparison.Ordinal)).ToArray();

        return exact
            .Select(e => e.Application with { MatchKind = MatchKind.Exact })
            .Concat(prefix
                .OrderBy(e => e.Key.Length)
                .Select(e => e.Application with { MatchKind = MatchKind.Prefix }))
            .Concat(contains
                .OrderBy(e => e.Key.Length)
                .Select(e => e.Application with { MatchKind = MatchKind.Contains }))
            .Take(maxResults)
            .ToArray();
    }

    /// <summary>Сбрасывает кэш. Следующий поиск заново читает источники.</summary>
    public void Refresh()
    {
        lock (_syncRoot)
        {
            _entries = null;
        }
    }

    private IReadOnlyList<Entry> GetEntries()
    {
        lock (_syncRoot)
        {
            if (_entries is not null && _clock() - _loadedAt < _cacheLifetime)
            {
                return _entries;
            }

            _entries = Load();
            _loadedAt = _clock();
            return _entries;
        }
    }

    private Entry[] Load()
    {
        var byKey = new Dictionary<string, (int Priority, InstalledApplication App)>(StringComparer.Ordinal);

        foreach (var source in _sources)
        {
            IEnumerable<InstalledApplication> found;

            try
            {
                found = source.Enumerate(CancellationToken.None).ToArray();
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or System.Security.SecurityException)
            {
                // Один сломанный источник не должен ломать поиск.
                continue;
            }

            foreach (var app in found)
            {
                var key = ApplicationNames.Normalize(app.Name);

                if (key.Length == 0)
                {
                    continue;
                }

                // Одно название — одна запись. Побеждает источник с большим приоритетом.
                if (!byKey.TryGetValue(key, out var existing) || source.Priority > existing.Priority)
                {
                    byKey[key] = (source.Priority, app);
                }
            }
        }

        return byKey
            .Select(pair => new Entry(pair.Key, pair.Value.App))
            .ToArray();
    }

    private sealed record Entry(string Key, InstalledApplication Application);
}
