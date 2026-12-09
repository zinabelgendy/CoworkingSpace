using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Common;

/// <summary>
/// Turns known failures into clear answers instead of a 500:
/// - BadHttpRequestException ("Create your workspace first.") → its status, plain text
/// - two saves of the same new row at once → 409
/// - the client gave up waiting → nothing to send
/// Anything else falls through to the default handler: a 500 problem JSON
/// with a trace id and no internal details.
/// </summary>
public sealed class ApiExceptionHandler(IProblemDetailsService problems, ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        switch (exception)
        {
            case BadHttpRequestException badRequest:
                context.Response.StatusCode = badRequest.StatusCode;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync(badRequest.Message, cancellationToken);
                return true;

            case DbUpdateException { InnerException: SqlException { Number: 2627 or 2601 } }:
            case DbUpdateConcurrencyException:
                logger.LogInformation("Conflicting save on {Path}", context.Request.Path);
                return await Problem(context, StatusCodes.Status409Conflict, "Saved at the same time",
                    "Another device saved this at the same moment. Try again.");

            case OperationCanceledException when context.RequestAborted.IsCancellationRequested:
                context.Response.StatusCode = 499; // client closed the request
                return true;

            default:
                return false;
        }
    }

    async ValueTask<bool> Problem(HttpContext context, int status, string title, string detail)
    {
        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail },
        });
    }
}
