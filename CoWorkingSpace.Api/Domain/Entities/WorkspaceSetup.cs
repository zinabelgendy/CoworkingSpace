namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// How the workspace is set up in the app: every space with its prices,
/// walk-in rules, shifts, plans, kitchen items, staff (names and PIN hashes,
/// never PINs) and opening hours. One row per workspace.
/// </summary>
/// <remarks>
/// Kept as one versioned JSON document because the app edits it as a whole
/// and its shape (a price model per space, per computer, per room) changes
/// with the app. <see cref="Version"/> is the document's schema version, so
/// older documents can be upgraded by the app when it reads them.
/// </remarks>
public class WorkspaceSetup
{
    public int WorkspaceId { get; set; }

    /// <summary>Schema version of <see cref="Document"/>.</summary>
    public int Version { get; set; }

    /// <summary>The setup as JSON (an object).</summary>
    public string Document { get; set; } = "{}";

    public DateTimeOffset UpdatedAt { get; set; }
}
