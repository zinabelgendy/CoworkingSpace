using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// Stops two devices from giving the same place to two customers at the
/// same moment.
///
/// The app knows when a place is taken, from the visits and bookings it has
/// loaded. So a save that takes a place says how far it has loaded
/// (<c>?since=</c>, the stamp of <c>GET /api/sync</c>). When another device
/// saved a visit or a booking after that, the answer is 412 and nothing is
/// saved: the app loads what is new, looks at the place again and sends the
/// save again, or asks staff to move one of the two.
///
/// Saves of a workspace go one after the other here, so nobody slips in
/// between the look and the save. A save without <c>since</c> (a payment, a
/// note, an app from before this) is not stopped.
/// </summary>
public sealed class PlaceGuard(ICurrentWorkspace workspace, RecentChanges changes, SavesInTurn saves)
    : IAsyncActionFilter
{
    /// <summary>The stamp the app has loaded up to; empty when it has loaded nothing yet.</summary>
    public const string Since = "since";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsPost(request.Method) && !HttpMethods.IsPut(request.Method))
        {
            await next();
            return;
        }
        var id = await workspace.IdAsync();
        using var turn = await saves.EnterAsync(id, context.HttpContext.RequestAborted);
        if (request.Query.TryGetValue(Since, out var since)
            && changes.SavedElsewhere(id, since, SavingDevice.Of(request), typeof(Visit), typeof(Booking)))
        {
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status412PreconditionFailed,
                Title = "Something was saved on another device meanwhile. Load it first.",
            })
            { StatusCode = StatusCodes.Status412PreconditionFailed };
            return;
        }
        await next();
    }
}

/// <summary>
/// The open app a save comes from (<c>?device=</c>), so that its own saves
/// don't count as somebody else's.
/// </summary>
public static class SavingDevice
{
    const int Longest = 40;

    public static string? Of(HttpRequest request)
    {
        var device = request.Query["device"].ToString();
        return device.Length is > 0 and <= Longest ? device : null;
    }
}
