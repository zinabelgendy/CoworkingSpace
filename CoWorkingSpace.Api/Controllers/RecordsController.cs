using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// The same five calls for every record type the app syncs:
/// GET list, GET one, POST create, PUT create-or-replace, DELETE.
///
/// Built for an offline app that retries: POST of an id that already
/// exists replaces it, PUT of a new id creates it, and DELETE of a missing
/// id still succeeds. A retried request never fails because the first try
/// actually got through.
/// </summary>
[ApiController]
[Authorize(Roles = "Owner")]
[Produces("application/json")]
public abstract class RecordsController<T>(
    AppDbContext db, ICurrentWorkspace workspace, TimeProvider time, RecentChanges changes)
    : ControllerBase where T : WorkspaceRecord
{
    protected AppDbContext Db => db;
    protected RecentChanges Changes => changes;

    /// <summary>All of this workspace's records.</summary>
    [HttpGet]
    public async Task<ActionResult<List<T>>> List(CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        return await db.Set<T>().AsNoTracking().Where(r => r.WorkspaceId == id).ToListAsync(ct);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<T>> Get(string id, CancellationToken ct)
    {
        var workspaceId = await workspace.IdAsync();
        var record = await db.Set<T>().AsNoTracking()
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == id, ct);
        return record is null ? NotFound("Not found.") : record;
    }

    /// <summary>Creates the record (or replaces it when the id already exists).</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<T>> Create(T record, CancellationToken ct)
    {
        var created = await SaveAsync(record, ct);
        return created
            ? CreatedAtAction(nameof(Get), new { id = record.Id }, record)
            : Ok(record);
    }

    /// <summary>Replaces the record, or creates it when it does not exist yet.</summary>
    [HttpPut("{id}")]
    public async Task<ActionResult<T>> Put(string id, T record, CancellationToken ct)
    {
        if (record.Id != id)
            return BadRequest("The id in the address and in the body must be the same.");
        await SaveAsync(record, ct);
        return Ok(record);
    }

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var workspaceId = await workspace.IdAsync();
        if (await RefuseDeleteAsync(workspaceId, id, ct) is { } why)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: why);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await OnDeleteAsync(workspaceId, id, ct);
            await db.Set<T>().Where(r => r.WorkspaceId == workspaceId && r.Id == id)
                .ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            TellOthersDeleted(workspaceId, id);
        }
        return NoContent();
    }

    /// <summary>Why this record may not be deleted; null when it may.</summary>
    protected virtual Task<string?> RefuseDeleteAsync(int workspaceId, string id, CancellationToken ct) =>
        Task.FromResult<string?>(null);

    /// <summary>Removes rows that depend on the deleted record.</summary>
    protected virtual Task OnDeleteAsync(int workspaceId, string id, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>Open screens take the record away at their next look.</summary>
    protected virtual void TellOthersDeleted(int workspaceId, string id) =>
        changes.Add<T>(workspaceId, id, SavingDevice.Of(Request));

    /// <summary>Fills in what the app that sent the record doesn't know of yet.</summary>
    protected virtual void Complete(T record, T? existing) { }

    async Task<bool> SaveAsync(T record, CancellationToken ct)
    {
        var workspaceId = await workspace.IdAsync();
        record.WorkspaceId = workspaceId;
        record.UpdatedAt = time.GetUtcNow();

        var existing = await db.Set<T>().FindAsync([workspaceId, record.Id], ct);
        Complete(record, existing);
        if (existing is null)
            db.Set<T>().Add(record);
        else
            db.Entry(existing).CurrentValues.SetValues(record);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            // Also when the request was cut off: it may have been saved just
            // before, and reading a record once too often does no harm.
            changes.Add<T>(workspaceId, record.Id, SavingDevice.Of(Request));
        }
        return existing is null;
    }
}

/// <summary>
/// Customers are kept: one with anything recorded can't be deleted. Only a
/// customer just made by a check-in that is undone (its visit gone first)
/// goes.
/// </summary>
[Route("api/customers")]
public class CustomersController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<Customer>(db, ws, time, changes)
{
    protected override async Task<string?> RefuseDeleteAsync(int workspaceId, string id, CancellationToken ct) =>
        await CustomerHistory.HasAnyAsync(Db, workspaceId, id, ct)
            ? "Customers can't be deleted: their visits, bookings and payments are kept."
            : null;
}

[Route("api/visits")]
[ServiceFilter<PlaceGuard>]
public class VisitsController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<Visit>(db, ws, time, changes);

[Route("api/bookings")]
[ServiceFilter<PlaceGuard>]
public class BookingsController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<Booking>(db, ws, time, changes)
{
    /// <summary>An app from before sessions had their own times keeps the ones stored.</summary>
    protected override void Complete(Booking record, Booking? existing) =>
        record.SessionChanges ??= existing?.SessionChanges ?? [];
}

[Route("api/tasks")]
public class TasksController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<WorkspaceTask>(db, ws, time, changes);

[Route("api/products")]
public class ProductsController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<Product>(db, ws, time, changes);

[Route("api/money-entries")]
public class MoneyEntriesController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<MoneyEntry>(db, ws, time, changes);

[Route("api/bills")]
public class BillsController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<Bill>(db, ws, time, changes);

[Route("api/questions")]
public class QuestionsController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<CustomerQuestion>(db, ws, time, changes)
{
    /// <summary>A deleted question takes its answers with it.</summary>
    protected override Task OnDeleteAsync(int workspaceId, string id, CancellationToken ct) =>
        Db.QuestionResponses.Where(r => r.WorkspaceId == workspaceId && r.QuestionId == id)
            .ExecuteDeleteAsync(ct);

    /// <summary>With all its answers: rare enough to load everything again.</summary>
    protected override void TellOthersDeleted(int workspaceId, string id) => Changes.Forget(workspaceId);
}

[Route("api/question-responses")]
public class QuestionResponsesController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<QuestionResponse>(db, ws, time, changes);

[Route("api/shifts")]
public class ShiftsController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<Shift>(db, ws, time, changes);

/// <summary>What staff changed on visits and bookings. Undo removes its entry.</summary>
[Route("api/change-log")]
public class ChangeLogController(AppDbContext db, ICurrentWorkspace ws, TimeProvider time, RecentChanges changes)
    : RecordsController<ChangeLogEntry>(db, ws, time, changes);
