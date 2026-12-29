using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Account;

/// <summary>Saved workspaces: a visitor's, or a guest's on their phone (rule 14.8).</summary>
public class SavedPlaces(AppDbContext db)
{
    IQueryable<SavedWorkspace> Of(VisitorIdentity who) => who.VisitorId is { } visitor
        ? db.SavedWorkspaces.Where(s => s.VisitorId == visitor)
        : db.SavedWorkspaces.Where(s => s.SessionId == who.SessionId);

    /// <summary>What the app knows them by, newest first.</summary>
    public Task<List<string>> ListAsync(VisitorIdentity who, CancellationToken ct) => (
        from saved in Of(who)
        join listing in db.Listings on saved.WorkspaceId equals listing.WorkspaceId
        where listing.IsPublished
        orderby saved.Id descending
        select listing.PublicId).ToListAsync(ct);

    /// <summary>Saving twice is the same as once.</summary>
    public Task SaveAsync(VisitorIdentity who, int workspaceId, CancellationToken ct) =>
        db.LockedAsync([DbLocks.Session(who.SessionId)], async () =>
        {
            if (await Of(who).AnyAsync(s => s.WorkspaceId == workspaceId, ct)) return false;
            db.SavedWorkspaces.Add(new()
            {
                VisitorId = who.VisitorId, SessionId = who.VisitorId is null ? who.SessionId : null, WorkspaceId = workspaceId,
            });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

    public Task RemoveAsync(VisitorIdentity who, string id, CancellationToken ct) =>
        Of(who).Where(s => db.Listings.Any(l => l.WorkspaceId == s.WorkspaceId && l.PublicId == id)).ExecuteDeleteAsync(ct);
}
