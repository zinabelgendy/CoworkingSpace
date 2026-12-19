using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Data;

/// <summary>Removes workspaces with everything saved in them.</summary>
public static class WorkspaceDeletion
{
    /// <summary>
    /// Deletes <paramref name="gone"/> and all their records. Call it inside
    /// a transaction, so it is all of it or nothing.
    /// </summary>
    public static async Task DeleteWorkspacesAsync(this AppDbContext db, List<int> gone, CancellationToken ct)
    {
        // These don't go with the workspace by themselves; all the rest
        // does (see AppDbContext).
        await db.VirtualServices
            .Where(v => db.Spaces.Any(s => s.Id == v.SpaceId && gone.Contains(s.WorkspaceId))).ExecuteDeleteAsync(ct);
        await db.Spaces.Where(s => gone.Contains(s.WorkspaceId)).ExecuteDeleteAsync(ct);
        await db.OpeningHours.Where(h => gone.Contains(h.WorkspaceId)).ExecuteDeleteAsync(ct);
        await db.Staff.Where(s => gone.Contains(s.WorkspaceId)).ExecuteDeleteAsync(ct);
        await db.Devices.Where(d => gone.Contains(d.WorkspaceId)).ExecuteDeleteAsync(ct);
        await db.Plans.Where(p => gone.Contains(p.WorkspaceId)).ExecuteDeleteAsync(ct);
        await db.Workspaces.Where(w => gone.Contains(w.Id)).ExecuteDeleteAsync(ct);
    }
}
