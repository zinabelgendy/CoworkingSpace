using CoWorkingSpace.Api.Common;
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

    /// <summary>
    /// The owner's account, unless it is the admin's. Their email can sign up
    /// again. Call it inside a transaction, after their workspaces are gone.
    /// </summary>
    public static async Task DeleteLoginAsync(this AppDbContext db, string userId, CancellationToken ct)
    {
        var isAdmin = await db.UserRoles.AnyAsync(
            r => r.UserId == userId && db.Roles.Any(role => role.Id == r.RoleId && role.Name == AdminAccount.Role), ct);
        if (isAdmin) return;
        await db.UserRoles.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserClaims.Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserLogins.Where(l => l.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(ct); // with their sessions
    }
}
