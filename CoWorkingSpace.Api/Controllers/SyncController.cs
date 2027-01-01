using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// Everything the app needs to open a workspace, in one request. Or, when
/// <see cref="Partial"/>, only the records saved since the app's last load:
/// those in <see cref="Removed"/> (collection → ids) are gone, and Settings
/// is left out when it didn't change.
/// </summary>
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
    WorkspaceSettings? Settings,
    DateTimeOffset ServerTime,
    string Stamp,
    bool Partial,
    Dictionary<string, List<string>>? Removed);

[ApiController]
[Route("api")]
[Authorize(Roles = "Owner")]
[Produces("application/json")]
public class SyncController(
    AppDbContext db, ICurrentWorkspace workspace, TimeProvider time, RecentChanges changes) : ControllerBase
{
    /// <summary>
    /// All records and settings of the workspace (the app's start-up load).
    /// With <paramref name="since"/>, the stamp of the app's last load, only
    /// what was saved after it: 204 when that is nothing, and everything
    /// when the stamp is not known any more.
    /// </summary>
    [HttpGet("sync")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<WorkspaceSnapshot>> Snapshot(
        [FromQuery] string? since = null, CancellationToken ct = default)
    {
        var id = await workspace.IdAsync();
        var (stamp, changed) = changes.Read(id, since);
        if (changed is { IsEmpty: true }) return NoContent();

        var removed = new Dictionary<string, List<string>>();
        // One DbContext runs one query at a time; each is an index range scan
        // on (WorkspaceId, Id), so this stays fast as data grows.
        return new WorkspaceSnapshot(
            await Load(db.Customers, "customers"),
            await Load(db.Visits, "visits"),
            await Load(db.Bookings, "bookings"),
            await Load(db.Tasks, "tasks"),
            await Load(db.Products, "products"),
            await Load(db.MoneyEntries, "moneyEntries"),
            await Load(db.Bills, "bills"),
            await Load(db.Questions, "questions"),
            await Load(db.QuestionResponses, "questionResponses"),
            await Load(db.Shifts, "shifts"),
            await Load(db.ChangeLog, "changeLog"),
            changed is { Settings: false } ? null : await SettingsFor(db, id, ct),
            time.GetUtcNow(),
            stamp,
            Partial: changed is not null,
            removed.Count == 0 ? null : removed);

        async Task<List<T>> Load<T>(DbSet<T> set, string collection) where T : WorkspaceRecord
        {
            var records = set.AsNoTracking().Where(r => r.WorkspaceId == id);
            if (changed is null) return await records.ToListAsync(ct);

            var ids = changed.IdsOf<T>();
            if (ids.Count == 0) return [];
            var found = await records.Where(r => ids.Contains(r.Id)).ToListAsync(ct);
            var gone = ids.Except(found.Select(r => r.Id)).ToList();
            if (gone.Count > 0) removed[collection] = gone;
            return found;
        }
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
        try
        {
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            changes.AddSettings(id);
        }
        return settings;
    }

    static async Task<WorkspaceSettings> SettingsFor(AppDbContext db, int workspaceId, CancellationToken ct) =>
        await db.WorkspaceSettings.AsNoTracking().FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId, ct)
        ?? new WorkspaceSettings { WorkspaceId = workspaceId };
}
