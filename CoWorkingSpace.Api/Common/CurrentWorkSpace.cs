using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// The workspace a request is about: the signed-in owner's main one, or the
/// branch of theirs named in <see cref="Header"/>. Only their own can be
/// named. Kept in memory for a minute so most requests skip this database
/// lookup. A blocked workspace answers 423: the app then keeps its unsent
/// changes instead of dropping them.
/// </summary>
public class CurrentWorkspace(
    AppDbContext db, IHttpContextAccessor http, IMemoryCache cache, TimeProvider time) : ICurrentWorkspace
{
    /// <summary>The id of the branch the app is showing; not sent for the main workspace.</summary>
    public const string Header = "X-Branch";

    List<Found>? _mine;

    public static string CacheKey(string userId) => $"workspace-of:{userId}";

    public async Task<int> IdAsync() =>
        await FindIdAsync()
        ?? throw new BadHttpRequestException("Create your workspace first.", StatusCodes.Status409Conflict);

    public async Task<int?> FindIdAsync()
    {
        var mine = await MineAsync();
        if (mine.Find(w => w.IsMain) is not { } main) return null;
        var shown = http.HttpContext!.Request.Headers[Header].ToString();
        var found = shown.Length == 0
            ? main
            : mine.Find(w => w.Id.ToString() == shown)
                ?? throw new BadHttpRequestException(
                    "This branch no longer exists.", StatusCodes.Status410Gone);
        if (main.IsBlocked || found.IsBlocked)
            throw new BadHttpRequestException(
                "This workspace is blocked. Contact Flatseat to open it again.", StatusCodes.Status423Locked);
        return found.Id;
    }

    public async Task<int> MainIdAsync()
    {
        await IdAsync();
        return (await MineAsync()).Single(w => w.IsMain).Id;
    }

    public async Task RequirePlanAsync(SubscriptionPlan least)
    {
        var main = await MainIdAsync();
        var paid = (await MineAsync()).Single(w => w.Id == main);
        if (paid.Plan < least || !SubscriptionRules.IsRunning(paid.Plan, paid.PaidUntil, time.GetUtcNow()))
            throw new BadHttpRequestException(
                $"This is part of the {least} plan. The owner can ask for it in the app.",
                StatusCodes.Status402PaymentRequired);
    }

    /// <summary>The owner's main workspace and its branches; empty before they create one.</summary>
    async Task<List<Found>> MineAsync()
    {
        if (_mine is not null) return _mine;
        var userId = http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new BadHttpRequestException("Please log in again.", StatusCodes.Status401Unauthorized);

        var found = await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return await db.Workspaces.AsNoTracking().Where(w => w.OwnerUserId == userId)
                .Select(w => new Found(
                    w.Id, w.MainWorkspaceId == null, w.BlockedAt != null, w.SubscriptionPlan, w.PaidUntil))
                .ToListAsync();
        }) ?? [];
        if (found.Count == 0) cache.Remove(CacheKey(userId)); // they may create it any moment
        return _mine = found;
    }

    sealed record Found(int Id, bool IsMain, bool IsBlocked, SubscriptionPlan Plan, DateOnly? PaidUntil);
}
