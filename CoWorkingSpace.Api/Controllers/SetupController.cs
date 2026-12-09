using System.Text.Json;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>The workspace setup: spaces and prices, plans, kitchen items, staff.</summary>
[ApiController]
[Route("api/setup")]
[Authorize(Roles = "Owner")]
[Produces("application/json")]
public class SetupController(AppDbContext db, ICurrentWorkspace workspace, TimeProvider time) : ControllerBase
{
    /// <summary>Largest setup accepted (characters of JSON).</summary>
    public const int MaxDocumentLength = 256 * 1024;

    /// <summary>The saved setup; 404 when none was saved yet.</summary>
    [HttpGet]
    [ProducesResponseType<SetupDocument>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SetupDocument>> Get(CancellationToken ct)
    {
        var id = await workspace.IdAsync();
        var row = await db.WorkspaceSetups.AsNoTracking()
            .FirstOrDefaultAsync(s => s.WorkspaceId == id, ct);
        if (row is null) return Problem(statusCode: 404, title: "No setup saved yet.");
        using var json = JsonDocument.Parse(row.Document);
        return new SetupDocument(row.Version, json.RootElement.Clone(), row.UpdatedAt);
    }

    /// <summary>Saves the whole setup (replaces the saved one).</summary>
    [HttpPut]
    [ProducesResponseType<SetupDocument>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SetupDocument>> Put(SetupDocument body, CancellationToken ct)
    {
        if (Invalid(body.Document) is { } problem)
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["document"] = [problem] }));

        var id = await workspace.IdAsync();
        var row = await db.WorkspaceSetups.FirstOrDefaultAsync(s => s.WorkspaceId == id, ct);
        if (row is null)
        {
            row = new WorkspaceSetup { WorkspaceId = id };
            db.WorkspaceSetups.Add(row);
        }
        row.Version = body.Version;
        row.Document = body.Document.GetRawText();
        row.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return body with { UpdatedAt = row.UpdatedAt };
    }

    /// <summary>Why <paramref name="document"/> can't be saved, or null.</summary>
    internal static string? Invalid(JsonElement document)
    {
        if (document.ValueKind != JsonValueKind.Object) return "Send the setup as a JSON object.";
        if (document.GetRawText().Length > MaxDocumentLength) return "The setup is too large.";
        // PINs must never reach the server: only salted hashes ("pinHash").
        return HasPlainPin(document) ? "Send PIN hashes, never PINs." : null;
    }

    private static bool HasPlainPin(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Any(p =>
            p.Name.Equals("pin", StringComparison.OrdinalIgnoreCase) ||
            p.Name.Equals("ownerPin", StringComparison.OrdinalIgnoreCase) ||
            HasPlainPin(p.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(HasPlainPin),
        _ => false,
    };
}
