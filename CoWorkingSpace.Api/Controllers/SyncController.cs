using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>Everything the app needs to open a workspace, in one request.</summary>
public record WorkspaceSnapshot(
    List<Customer> Customers,
    List<Visit> Visits,
    List<Booking> Bookings,
    List<WorkspaceTask> Tasks,
    List<Product> Products,
    List<MoneyEntry> MoneyEntries,
    List<Bill> Bills,
    List<CustomerQuestion> Questions,
    List<QuestionResponse> QuestionResponses,
    List<Shift> Shifts,
    List<ChangeLogEntry> ChangeLog,
    WorkspaceSettings Settings,
    DateTimeOffset ServerTime);

[ApiController]
[Route("api")]
[Authorize(Roles = "Owner")]
[Produces("application/json")]
public class SyncController(AppDbContext db, ICurrentWorkspace workspace, TimeProvider time) : ControllerBase
{
    /// <summary>All records and settings of the workspace (the app's start-up load).</summary>
    [HttpGet("sync")]
    public async Task<ActionResult<WorkspaceSnapshot>> Snapshot(CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        // One DbContext runs one query at a time; each is an index range scan
        // on (WorkspaceId, Id), so this stays fast as data grows.
        return new WorkspaceSnapshot(
            await All(db.Customers, id, ct),
            await All(db.Visits, id, ct),
            await All(db.Bookings, id, ct),
            await All(db.Tasks, id, ct),
            await All(db.Products, id, ct),
            await All(db.MoneyEntries, id, ct),
            await All(db.Bills, id, ct),
            await All(db.Questions, id, ct),
            await All(db.QuestionResponses, id, ct),
            await All(db.Shifts, id, ct),
            await All(db.ChangeLog, id, ct),
            await SettingsFor(db, id, ct),
            time.GetUtcNow());
    }

    [HttpGet("settings")]
    public async Task<ActionResult<WorkspaceSettings>> GetSettings(CancellationToken ct) =>
        await SettingsFor(db, await workspace.IdAsync(), ct);

    [HttpPut("settings")]
    public async Task<ActionResult<WorkspaceSettings>> PutSettings(WorkspaceSettings settings, CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        settings.WorkspaceId = id;
        settings.UpdatedAt = time.GetUtcNow();
        var existing = await db.WorkspaceSettings.FindAsync([id], ct);
        if (existing is null) db.WorkspaceSettings.Add(settings);
        else db.Entry(existing).CurrentValues.SetValues(settings);
        await db.SaveChangesAsync(ct);
        return settings;
    }

    static Task<List<T>> All<T>(DbSet<T> set, int workspaceId, CancellationToken ct)
        where T : WorkspaceRecord =>
        set.AsNoTracking().Where(r => r.WorkspaceId == workspaceId).ToListAsync(ct);

    static async Task<WorkspaceSettings> SettingsFor(AppDbContext db, int workspaceId, CancellationToken ct) =>
        await db.WorkspaceSettings.AsNoTracking().FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId, ct)
        ?? new WorkspaceSettings { WorkspaceId = workspaceId };
}
