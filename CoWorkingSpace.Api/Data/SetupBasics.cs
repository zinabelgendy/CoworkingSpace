using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Data;

/// <summary>
/// The owner's name and the place as last saved in the app's settings. Only
/// these are read out of the setup, not the whole document.
/// </summary>
public sealed record SetupBasics(int WorkspaceId, string? OwnerName, string? City, string? Area)
{
    public static IQueryable<SetupBasics> In(AppDbContext db) =>
        db.Database.SqlQuery<SetupBasics>($"""
            SELECT WorkspaceId, JSON_VALUE(Document, '$.ownerName') AS OwnerName,
                   JSON_VALUE(Document, '$.city') AS City, JSON_VALUE(Document, '$.area') AS Area
            FROM WorkspaceSetups
            """);

    public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
