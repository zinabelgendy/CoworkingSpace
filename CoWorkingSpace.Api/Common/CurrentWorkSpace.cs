using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace CoWorkingSpace.Api.Common;

public class CurrentWorkspace(AppDbContext db, IHttpContextAccessor http) : ICurrentWorkspace
{
    int? _id;

    public async Task<int> IdAsync()
    {
        if (_id is int id) return id;
        var userId = http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier);
        _id = await db.Workspaces.Where(w => w.OwnerUserId == userId)
            .Select(w => (int?)w.Id).FirstOrDefaultAsync();
        return _id ?? throw new BadHttpRequestException("Create your workspace first.");
    }
}