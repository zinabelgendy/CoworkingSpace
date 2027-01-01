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

    /// <param name="device">The open app that saved it, when it said so.</param>
    public void Add<T>(int workspaceId, string id, string? device = null) where T : WorkspaceRecord =>
        LogOf(workspaceId).Add(new(new(typeof(T), id), device));

    public void AddSettings(int workspaceId) =>
        LogOf(workspaceId).Add(new(new(typeof(WorkspaceSettings), ""), Device: null));

    /// <summary>More changed than is worth listing: every screen loads everything again.</summary>
    public void Forget(int workspaceId) => LogOf(workspaceId).Forget();

    /// <summary>
    /// The stamp of now, and what was saved after <paramref name="since"/>
    /// (null: not known, load everything). Ask before reading the database:
    /// what is saved in between then comes again with the next call.
    /// </summary>
    public (string Stamp, ChangedRecords? Changed) Read(int workspaceId, string? since)
    {
        var (last, changed) = LogOf(workspaceId).Since(NumberIn(workspaceId, since));
        return (
            string.Create(CultureInfo.InvariantCulture, $"{StartOf(workspaceId)}{last}"),
            changed is null ? null : new ChangedRecords(changed.Select(c => c.Key)));
    }

    /// <summary>
    /// Whether anyone but <paramref name="device"/> saved or deleted a record
    /// of these <paramref name="types"/> after <paramref name="since"/>. True
    /// as well when that isn't known.
    /// </summary>
    public bool SavedElsewhere(int workspaceId, string? since, string? device, params Type[] types)
    {
        var (_, changed) = LogOf(workspaceId).Since(NumberIn(workspaceId, since));
        return changed is null
            || changed.Any(c => types.Contains(c.Key.Type) && (c.Device is null || c.Device != device));
    }

    string StartOf(int workspaceId) => $"{_run}.{workspaceId}.";

    /// <summary>The number in a stamp of this run and workspace; null for any other.</summary>
    long? NumberIn(int workspaceId, string? stamp)
    {
        var start = StartOf(workspaceId);
        return stamp is not null && stamp.StartsWith(start, StringComparison.Ordinal)
            && long.TryParse(stamp.AsSpan(start.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;
    }

    Log LogOf(int workspaceId) => _logs.GetOrAdd(workspaceId, _ => new Log());

    sealed class Log
    {
        readonly Lock _lock = new();
        readonly Queue<Change> _changes = new();
        long _last;

        public void Add(Change change)
        {
            lock (_lock)
            {
                _last++;
                _changes.Enqueue(change);
                if (_changes.Count > Kept) _changes.Dequeue();
            }
        }

        public void Forget()
        {
            lock (_lock)
            {
                _last++;
                _changes.Clear();
            }
        }

        public (long Last, List<Change>? Changed) Since(long? known)
        {
            lock (_lock)
            {
                var missed = _last - known;
                return missed is null or < 0 || missed > _changes.Count
                    ? (_last, null)
                    : (_last, [.. _changes.Skip(_changes.Count - (int)missed.Value)]);
            }
        }
    }

    readonly record struct Change(RecordKey Key, string? Device);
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
