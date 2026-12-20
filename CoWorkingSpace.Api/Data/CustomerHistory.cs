using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Data;

/// <summary>
/// Whether anything was recorded for a customer: a visit (theirs or as a
/// guest), a booking (theirs or as a guest), money, a bill or an answer.
/// A customer with any of it is never deleted, by staff or owner.
/// </summary>
public static class CustomerHistory
{
    public static async Task<bool> HasAnyAsync(AppDbContext db, int workspaceId, string id, CancellationToken ct) =>
        await db.Visits.AnyAsync(r => r.WorkspaceId == workspaceId && r.CustomerId == id, ct)
        || await db.Bookings.AnyAsync(r => r.WorkspaceId == workspaceId && r.CustomerId == id, ct)
        || await db.MoneyEntries.AnyAsync(r => r.WorkspaceId == workspaceId && r.CustomerId == id, ct)
        || await db.Bills.AnyAsync(r => r.WorkspaceId == workspaceId && r.CustomerId == id, ct)
        || await db.QuestionResponses.AnyAsync(r => r.WorkspaceId == workspaceId && r.CustomerId == id, ct)
        || await AsGuestAsync(db, workspaceId, id, ct);

    // Guests are kept as JSON ([{"customerId": …}]), so they are read there.
    static async Task<bool> AsGuestAsync(AppDbContext db, int workspaceId, string id, CancellationToken ct) =>
        await db.Database.SqlQuery<int>($"""
            SELECT 1 AS Value FROM Visits v CROSS APPLY OPENJSON(v.Guests) WITH (CustomerId nvarchar(64) '$.customerId') g
            WHERE v.WorkspaceId = {workspaceId} AND g.CustomerId = {id}
            UNION ALL
            SELECT 1 AS Value FROM Bookings b CROSS APPLY OPENJSON(b.Guests) WITH (CustomerId nvarchar(64) '$.customerId') g
            WHERE b.WorkspaceId = {workspaceId} AND g.CustomerId = {id}
            """).AnyAsync(ct);
}
