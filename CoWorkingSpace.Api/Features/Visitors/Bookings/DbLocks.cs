using CoWorkingSpace.Api.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Bookings;

/// <summary>
/// One at a time, also when two requests come in the same millisecond. "Is
/// it free?" and "book it" are two steps, and without a lock two people
/// could both get "yes" to the first one.
/// </summary>
public static class DbLocks
{
    const int WaitedTooLong = 50001;

    /// <summary>One space of a listed workspace. Whoever books it holds this.</summary>
    public static string Space(int spaceListingId) => $"visitor-space:{spaceListingId}";

    /// <summary>One phone: a second tap waits for the first one.</summary>
    public static string Session(Guid sessionId) => $"visitor-session:{sessionId:N}";

    /// <summary>One booking: also when a visitor has it open on two phones.</summary>
    public static string Booking(string publicId) => $"visitor-booking:{publicId}";

    /// <summary>The Inbox of one visitor, or of a guest's phone.</summary>
    public static string Inbox(Guid owner) => $"visitor-inbox:{owner:N}";

    /// <summary>The sign-in codes of one number.</summary>
    public static string Phone(string phone) => $"visitor-phone:{phone}";

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, while nobody else
    /// has any of <paramref name="names"/>. Always name them in the same
    /// order (the phone or the booking before the space), so two requests
    /// never wait for each other.
    /// </summary>
    public static async Task<T> LockedAsync<T>(
        this AppDbContext db, string[] names, Func<Task<T>> work, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var name in names) await LockAsync(db, name, ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <summary>The lock belongs to the transaction, and ends with it.</summary>
    static async Task LockAsync(AppDbContext db, string name, CancellationToken ct)
    {
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {name}, @LockMode = 'Exclusive', @LockTimeout = 10000;
                IF @result < 0 THROW 50001, 'Waited too long.', 1;
                """, ct);
        }
        catch (SqlException e) when (e.Number == WaitedTooLong)
        {
            throw new BadHttpRequestException("Very busy right now. Try again.", StatusCodes.Status503ServiceUnavailable);
        }
    }
}
