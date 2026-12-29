using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Features.Visitors.Entities;

/// <summary>
/// The tables of the visitor part. All of them are new: no table of the
/// front desk changes, and nothing there points to these.
/// </summary>
public static class VisitorModel
{
    /// <summary>Enums are saved by name, like the rest of the database.</summary>
    public static void Conventions(ModelConfigurationBuilder b)
    {
        b.Properties<VisitorSpaceKind>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<AppBookingKind>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<VisitorMessageKind>().HaveConversion<string>().HaveMaxLength(30);
    }

    public static void Configure(ModelBuilder b)
    {
        // Finding a place
        b.Entity<Listing>(e =>
        {
            e.ToTable("Listings");
            e.HasKey(l => l.WorkspaceId);
            e.Property(l => l.WorkspaceId).ValueGeneratedNever();
            // Goes with its workspace, when that is deleted.
            e.HasOne<Workspace>().WithOne().HasForeignKey<Listing>(l => l.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(l => l.PublicId).IsUnique();
            e.ComplexProperty(l => l.Address);
            e.ComplexProperty(l => l.Landmark);
            e.ComplexProperty(l => l.About);
            e.Property(l => l.Amenities).AsJson();
            e.Property(l => l.HouseRules).AsJson();
            e.HasMany(l => l.Spaces).WithOne().HasForeignKey(s => s.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SpaceListing>(e =>
        {
            e.ToTable("SpaceListings");
            e.HasIndex(s => s.PublicId).IsUnique();
            // One space of the setup is listed once.
            e.HasIndex(s => new { s.WorkspaceId, s.Type, s.Name }).IsUnique();
            e.Property(s => s.Amenities).AsJson();
        });
        b.Entity<SearchArea>(e =>
        {
            e.ToTable("SearchAreas");
            e.ComplexProperty(a => a.Name);
        });

        // People
        b.Entity<Visitor>(e =>
        {
            e.ToTable("Visitors");
            e.HasIndex(v => v.Phone).IsUnique();
        });
        b.Entity<VisitorSession>(e =>
        {
            e.ToTable("VisitorSessions");
            e.HasIndex(s => s.TokenHash).IsUnique();
            e.HasIndex(s => s.VisitorId);
            e.HasIndex(s => s.ExpiresAt);
            e.HasOne<Visitor>().WithMany().HasForeignKey(s => s.VisitorId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<LoginCode>(e =>
        {
            e.ToTable("LoginCodes");
            e.HasIndex(c => new { c.Phone, c.SentAt });
            e.HasIndex(c => c.SentAt);
        });
        b.Entity<SavedWorkspace>(e =>
        {
            e.ToTable("SavedWorkspaces");
            e.HasIndex(s => new { s.VisitorId, s.WorkspaceId }).IsUnique().HasFilter("[VisitorId] IS NOT NULL");
            e.HasIndex(s => new { s.SessionId, s.WorkspaceId }).IsUnique().HasFilter("[SessionId] IS NOT NULL");
            e.HasOne<Listing>().WithMany().HasForeignKey(s => s.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        });

        // Holding and booking
        b.Entity<Hold>(e =>
        {
            e.ToTable("Holds");
            e.HasIndex(h => h.SessionId);
            e.HasIndex(h => new { h.SpaceListingId, h.ExpiresAt });
            e.HasIndex(h => h.ExpiresAt);
            e.HasOne<SpaceListing>().WithMany().HasForeignKey(h => h.SpaceListingId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(h => h.Times).WithOne().HasForeignKey(t => t.HoldId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<HoldTime>(e =>
        {
            e.ToTable("HoldTimes");
            e.Property(t => t.Units).AsJson();
        });
        // No foreign keys to the workspace or the front desk's booking: what
        // a visitor booked stays theirs to read after either is deleted.
        b.Entity<AppBooking>(e =>
        {
            e.ToTable("AppBookings");
            e.HasIndex(x => x.PublicId).IsUnique();
            e.HasIndex(x => x.VisitorId);
            e.HasIndex(x => x.SessionId);
            e.HasIndex(x => x.ContactPhone);
            e.HasMany(x => x.Days).WithOne().HasForeignKey(d => d.AppBookingId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AppBookingDay>(e =>
        {
            e.ToTable("AppBookingDays");
            e.HasIndex(d => d.BookingId);
        });
        b.Entity<VisitorMessage>(e =>
        {
            e.ToTable("VisitorMessages");
            e.HasIndex(m => new { m.AppBookingId, m.Kind, m.StartsAt }).IsUnique();
            e.HasOne<AppBooking>().WithMany().HasForeignKey(m => m.AppBookingId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
