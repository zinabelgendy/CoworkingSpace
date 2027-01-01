using System.Collections.Concurrent;
using System.Globalization;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// What was saved in each workspace lately, so an open screen can ask every
/// few seconds "anything new since my last load?" and get only that, without
/// reading the database when nothing happened.
///
/// A stamp ("run.workspace.number") says how far a screen has come. Kept in
/// memory: after a restart, or when a screen is too far behind, its stamp is
/// not known any more and it loads everything once.
///
/// Every write of a <see cref="WorkspaceRecord"/> or of the settings must
/// call <see cref="Add"/> once it is in the database.
/// </summary>
public sealed class RecentChanges
{
    /// <summary>Changes remembered per workspace: a busy day's worth.</summary>
    public const int Kept = 1000;

    readonly string _run = Guid.NewGuid().ToString("N")[..8];
    readonly ConcurrentDictionary<int, Log> _logs = new();

    public void Add<T>(int workspaceId, string id) where T : WorkspaceRecord =>
        LogOf(workspaceId).Add(new(typeof(T), id));

    public void AddSettings(int workspaceId) => LogOf(workspaceId).Add(new(typeof(WorkspaceSettings), ""));

    /// <summary>More changed than is worth listing: every screen loads everything again.</summary>
    public void Forget(int workspaceId) => LogOf(workspaceId).Forget();

    /// <summary>
    /// The stamp of now, and what was saved after <paramref name="since"/>
    /// (null: not known, load everything). Ask before reading the database:
    /// what is saved in between then comes again with the next call.
    /// </summary>
    public (string Stamp, ChangedRecords? Changed) Read(int workspaceId, string? since)
    {
        var start = $"{_run}.{workspaceId}.";
        long? known = since is not null && since.StartsWith(start, StringComparison.Ordinal)
            && long.TryParse(since.AsSpan(start.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;
        var (last, changed) = LogOf(workspaceId).Since(known);
        return (string.Create(CultureInfo.InvariantCulture, $"{start}{last}"), changed);
    }

    Log LogOf(int workspaceId) => _logs.GetOrAdd(workspaceId, _ => new Log());

    sealed class Log
    {
        readonly Lock _lock = new();
        readonly Queue<RecordKey> _keys = new();
        long _last;

        public void Add(RecordKey key)
        {
            lock (_lock)
            {
                _last++;
                _keys.Enqueue(key);
                if (_keys.Count > Kept) _keys.Dequeue();
            }
        }

        public void Forget()
        {
            lock (_lock)
            {
                _last++;
                _keys.Clear();
            }
        }

        public (long Last, ChangedRecords? Changed) Since(long? known)
        {
            lock (_lock)
            {
                var missed = _last - known;
                return missed is null or < 0 || missed > _keys.Count
                    ? (_last, null)
                    : (_last, new ChangedRecords(_keys.Skip(_keys.Count - (int)missed.Value)));
            }
        }
    }
}

public readonly record struct RecordKey(Type Type, string Id);

/// <summary>The records saved or deleted since a stamp, each once.</summary>
public sealed class ChangedRecords(IEnumerable<RecordKey> keys)
{
    readonly HashSet<RecordKey> _keys = [.. keys];

    public bool IsEmpty => _keys.Count == 0;

    public bool Settings => _keys.Any(k => k.Type == typeof(WorkspaceSettings));

    public List<string> IdsOf<T>() where T : WorkspaceRecord =>
        [.. _keys.Where(k => k.Type == typeof(T)).Select(k => k.Id)];
}
