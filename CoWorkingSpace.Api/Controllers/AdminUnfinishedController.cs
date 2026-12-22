using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// For the admin only: owners who confirmed their email but stopped before
/// the end of the first-time setup, so someone can help them finish.
/// </summary>
/// <remarks>
/// Unfinished as the app sees it: no workspace of their own yet, or one
/// whose setup still has a step (the app clears it on "Go to dashboard").
/// A workspace kept before the server had the setup has no step: finished.
/// Branches don't count; the admin isn't an owner.
/// </remarks>
[ApiController]
[Route("api/admin/unfinished")]
[Authorize(Roles = AdminAccount.Role)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class AdminUnfinishedController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<AdminUnfinishedSetup>> List(CancellationToken ct)
    {
        var admins = from link in db.UserRoles
                     join role in db.Roles on link.RoleId equals role.Id
                     where role.Name == AdminAccount.Role
                     select link.UserId;
        var people = await db.Users.AsNoTracking()
            .Where(u => u.EmailConfirmed && !admins.Contains(u.Id))
            .Select(u => new
            {
                u.Email,
                Workspace = db.Workspaces
                    .Where(w => w.OwnerUserId == u.Id && w.MainWorkspaceId == null)
                    .OrderBy(w => w.Id)
                    .Select(w => new { w.Id, w.Name, w.Phone, w.PhoneCode })
                    .FirstOrDefault(),
                FirstLogin = db.UserSessions.Where(s => s.UserId == u.Id).Min(s => (DateTimeOffset?)s.CreatedAt),
                LastLogin = db.UserSessions.Where(s => s.UserId == u.Id).Max(s => (DateTimeOffset?)s.CreatedAt),
            })
            .ToListAsync(ct);
        var steps = await SetupStep.In(db).ToDictionaryAsync(s => s.WorkspaceId, ct);

        var unfinished = new List<AdminUnfinishedSetup>();
        foreach (var person in people)
        {
            var workspace = person.Workspace;
            var setup = workspace is null ? null : steps.GetValueOrDefault(workspace.Id);
            if (workspace is not null && setup is null) continue;
            var step = setup is null ? 1 : Math.Clamp(int.TryParse(setup.Step, out var n) ? n : 1, 1, SetupStep.Last);
            DateTimeOffset? lastSeen = (person.LastLogin, setup?.UpdatedAt) switch
            {
                ({ } login, { } saved) => login > saved ? login : saved,
                (var login, var saved) => login ?? saved,
            };
            unfinished.Add(new AdminUnfinishedSetup(
                person.Email ?? "", SetupBasics.Text(setup?.OwnerName), step,
                workspace?.Id, SetupBasics.Text(workspace?.Name),
                SetupBasics.Text(workspace?.Phone), workspace?.PhoneCode,
                person.FirstLogin, lastSeen));
        }
        return [.. unfinished.OrderByDescending(p => p.LastSeenAt ?? p.StartedAt ?? DateTimeOffset.MinValue)];
    }
}

/// <summary>
/// The step a workspace's first-time setup stopped at, for setups that
/// still have one. Only these fields are read out of the setup.
/// </summary>
public sealed record SetupStep(int WorkspaceId, string? Step, string? OwnerName, DateTimeOffset UpdatedAt)
{
    /// <summary>The app's last step: the preview with "Go to dashboard".</summary>
    public const int Last = 6;

    public static IQueryable<SetupStep> In(AppDbContext db) =>
        db.Database.SqlQuery<SetupStep>($"""
            SELECT WorkspaceId, JSON_VALUE(Document, '$.setupStep') AS Step,
                   JSON_VALUE(Document, '$.ownerName') AS OwnerName, UpdatedAt
            FROM WorkspaceSetups
            WHERE JSON_VALUE(Document, '$.setupStep') IS NOT NULL
            """);
}
