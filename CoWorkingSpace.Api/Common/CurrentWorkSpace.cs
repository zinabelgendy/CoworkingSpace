using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// The signed-in owner's workspace. Its id never changes once created, so it
/// is cached in memory and most requests skip this database lookup.
/// </summary>
public class CurrentWorkspace(AppDbContext db, IHttpContextAccessor http, IMemoryCache cache) : ICurrentWorkspace
{
    int? _id;

    public async Task<int> IdAsync()
    {
        if (_id is int id) return id;
        var userId = http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new BadHttpRequestException("Please log in again.", StatusCodes.Status401Unauthorized);

        var key = $"workspace-of:{userId}";
        if (cache.TryGetValue(key, out int cached)) return (_id = cached).Value;

        _id = await db.Workspaces.AsNoTracking().Where(w => w.OwnerUserId == userId)
            .Select(w => (int?)w.Id).FirstOrDefaultAsync();
        if (_id is not int found)
            throw new BadHttpRequestException("Create your workspace first.", StatusCodes.Status409Conflict);

        cache.Set(key, found, TimeSpan.FromMinutes(30));
        return found;
    }
}
