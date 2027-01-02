using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Services;

namespace CoWorkingSpace.Api.Features.Visitors.Bookings;

/// <summary>
/// Saves in the bookings and customers of a workspace, where its staff are
/// working too. Every change the app makes there goes through here:
/// it waits for its turn like the saves of staff, so both never give away the
/// same place, and the open screens hear what to load. Without that, staff
/// don't see it.
/// </summary>
public sealed class FrontDesk(SavesInTurn saves, RecentChanges changes)
{
    /// <summary>
    /// <paramref name="save"/> looks whether it is free and saves, and says
    /// what it changed. Take the locks of <see cref="DbLocks"/> inside it, never
    /// around it, so that nobody holds one while waiting for a turn.
    /// </summary>
    public async Task<T> SaveAsync<T>(int workspaceId, Func<DeskChanges, Task<T>> save, CancellationToken ct)
    {
        using var turn = await saves.EnterAsync(workspaceId, ct);
        var changed = new DeskChanges();
        try
        {
            return await save(changed);
        }
        finally
        {
            // Also when the request was cut off: it may have been saved just
            // before, and loading a record once too often does no harm.
            foreach (var id in changed.Customers) changes.Add<Customer>(workspaceId, id);
            foreach (var id in changed.Bookings) changes.Add<Booking>(workspaceId, id);
        }
    }
}

/// <summary>The ids of the records that one save added or changed.</summary>
public sealed class DeskChanges
{
    public List<string> Customers { get; } = [];
    public List<string> Bookings { get; } = [];
}
