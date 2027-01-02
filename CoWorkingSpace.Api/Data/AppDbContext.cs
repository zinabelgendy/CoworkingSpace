using System.Text.Json;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Visitors.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoWorkingSpace.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    // Workspace setup
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Space> Spaces => Set<Space>();
    public DbSet<VirtualService> VirtualServices => Set<VirtualService>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<PlanPrice> PlanPrices => Set<PlanPrice>();
    public DbSet<PlanChange> PlanChanges => Set<PlanChange>();
    public DbSet<OpeningHour> OpeningHours => Set<OpeningHour>();

    // The website's blog, written by the admin
    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();
    public DbSet<BlogImage> BlogImages => Set<BlogImage>();

    // Day-to-day data the app syncs (ids made by the app)
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<WorkspaceTask> Tasks => Set<WorkspaceTask>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<MoneyEntry> MoneyEntries => Set<MoneyEntry>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<CustomerQuestion> Questions => Set<CustomerQuestion>();
    public DbSet<QuestionResponse> QuestionResponses => Set<QuestionResponse>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<ChangeLogEntry> ChangeLog => Set<ChangeLogEntry>();
    public DbSet<WorkspaceSettings> WorkspaceSettings => Set<WorkspaceSettings>();
    public DbSet<WorkspaceSetup> WorkspaceSetups => Set<WorkspaceSetup>();

    // The workspace's own WhatsApp number
    public DbSet<WhatsAppConnection> WhatsAppConnections => Set<WhatsAppConnection>();
    public DbSet<WhatsAppMessage> WhatsAppMessages => Set<WhatsAppMessage>();

    // Logins
    public DbSet<UserSession> UserSessions => Set<UserSession>();

    // The visitor app (Features/Visitors)
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<SpaceListing> SpaceListings => Set<SpaceListing>();
    public DbSet<SearchArea> SearchAreas => Set<SearchArea>();
    public DbSet<Visitor> Visitors => Set<Visitor>();
    public DbSet<VisitorSession> VisitorSessions => Set<VisitorSession>();
    public DbSet<LoginCode> LoginCodes => Set<LoginCode>();
    public DbSet<SavedWorkspace> SavedWorkspaces => Set<SavedWorkspace>();
    public DbSet<Hold> Holds => Set<Hold>();
    public DbSet<AppBooking> AppBookings => Set<AppBooking>();
    public DbSet<VisitorMessage> VisitorMessages => Set<VisitorMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 2);

        // App enums are stored by name ("longTerm" → "LongTerm"), so reordering
        // them never changes the meaning of saved rows.
        b.Properties<SpaceType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<BookingKind>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<BookingStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<TaskRepeat>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<MoneyEntryKind>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<BillFrequency>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<QuestionType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<QuestionTiming>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<LinkEvery>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<ChangeTimes>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<AddPastVisits>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<ClashHandling>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<SubscriptionPlan>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<WhatsAppMessageStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<SubscriptionBilling>().HaveConversion<string>().HaveMaxLength(20);
        VisitorModel.Conventions(b);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // One main workspace per owner, also when two requests create it at
        // once, and any number of branches of it.
        b.Entity<Workspace>(e =>
        {
            e.Property(w => w.OwnerUserId).HasMaxLength(450);
            e.HasIndex(w => w.OwnerUserId).IsUnique().HasFilter("[MainWorkspaceId] IS NULL");
            e.HasOne<Workspace>().WithMany().HasForeignKey(w => w.MainWorkspaceId);
            // One branch per add, also when the retry arrives before the first is saved.
            e.HasIndex(w => new { w.MainWorkspaceId, w.AddKey }).IsUnique().HasFilter("[AddKey] IS NOT NULL");
            // Workspaces from before subscriptions are on the free plan.
            e.Property(w => w.SubscriptionPlan).HasDefaultValue(SubscriptionPlan.Free);
        });

        // The Flatseat prices; the admin changes them.
        b.Entity<PlanPrice>().HasData(PlanPrice.Defaults);

        // The article the website had before the admin could post.
        b.Entity<BlogPost>().HasData(BlogPost.ShiftCash);

        b.Entity<Staff>().HasIndex(s => new { s.WorkspaceId, s.PinHash })
            .IsUnique().HasFilter("[PinHash] <> ''");

        // avoids SQL Server "multiple cascade paths" errors
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;

        // What each workspace was on, over time; goes with its workspace.
        b.Entity<PlanChange>(e =>
        {
            e.HasOne<Workspace>().WithMany().HasForeignKey(c => c.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => new { c.WorkspaceId, c.At });
        });

        // ---- Synced records -------------------------------------------------
        // References between records (visit → customer …) are plain indexed
        // columns, not foreign keys: the app works offline and may send a
        // visit before the customer it points to, or keep a visit after its
        // customer is deleted. A foreign key would reject those and block the
        // app's queue of unsent changes.
        Record<Customer>(b, e =>
        {
            e.HasIndex(c => new { c.WorkspaceId, c.Phone });
            e.HasIndex(c => new { c.WorkspaceId, c.Name });
        });
        Record<Visit>(b, e =>
        {
            e.HasIndex(v => new { v.WorkspaceId, v.CheckedInAt });
            e.HasIndex(v => new { v.WorkspaceId, v.CustomerId });
            e.HasIndex(v => new { v.WorkspaceId, v.SpaceName });
            e.Property(v => v.Guests).AsJson();
            e.Property(v => v.Items).AsJson();
            e.Property(v => v.Moves).AsJson();
        });
        Record<Booking>(b, e =>
        {
            e.HasIndex(x => new { x.WorkspaceId, x.StartsAt });
            e.HasIndex(x => new { x.WorkspaceId, x.CustomerId });
            e.HasIndex(x => new { x.WorkspaceId, x.SpaceName });
            e.Property(x => x.Weekdays).AsJson();
            e.Property(x => x.Guests).AsJson();
            e.Property(x => x.SkippedDays).AsJson();
            e.Property(x => x.Dates).AsJson();
            e.Property(x => x.SessionChanges!).AsJson();
        });
        Record<WorkspaceTask>(b, e => e.HasIndex(t => new { t.WorkspaceId, t.DueAt }));
        Record<Product>(b, e => e.HasIndex(p => new { p.WorkspaceId, p.Name }));
        Record<MoneyEntry>(b, e =>
        {
            e.HasIndex(m => new { m.WorkspaceId, m.OccurredAt });
            e.HasIndex(m => new { m.WorkspaceId, m.BillId });
            e.HasIndex(m => new { m.WorkspaceId, m.ShiftId });
        });
        Record<Bill>(b, e => e.HasIndex(x => new { x.WorkspaceId, x.DueAt }));
        Record<CustomerQuestion>(b, e => e.Property(q => q.Options).AsJson());
        Record<QuestionResponse>(b, e => e.HasIndex(r => new { r.WorkspaceId, r.QuestionId }));
        Record<Shift>(b, e => e.HasIndex(s => new { s.WorkspaceId, s.StartedAt }));
        Record<ChangeLogEntry>(b, e =>
        {
            e.HasIndex(c => new { c.WorkspaceId, c.At });
            e.Property(c => c.Fields).AsJson();
        });

        b.Entity<WorkspaceSettings>(e =>
        {
            e.HasKey(s => s.WorkspaceId);
            e.HasOne<Workspace>().WithOne().HasForeignKey<WorkspaceSettings>(s => s.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Property(s => s.InvoiceHidden).AsJson();
            // Workspaces from before the setting: staff can, as until now.
            e.Property(s => s.ChangeTimes).HasDefaultValue(ChangeTimes.Staff);
            e.Property(s => s.AddPastVisits).HasDefaultValue(AddPastVisits.Staff);
            e.Property(s => s.ClashHandling).HasDefaultValue(ClashHandling.Both);
            // Without a sentinel, EF would read "off" on a new row as "not set".
            e.Property(s => s.StaffSeeDayLog).HasDefaultValue(true).HasSentinel(true);
        });

        b.Entity<WorkspaceSetup>(e =>
        {
            e.HasKey(s => s.WorkspaceId);
            e.HasOne<Workspace>().WithOne().HasForeignKey<WorkspaceSetup>(s => s.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Property(s => s.Document).HasColumnType("nvarchar(max)");
        });

        b.Entity<WhatsAppConnection>(e =>
        {
            e.HasKey(c => c.WorkspaceId);
            e.HasOne<Workspace>().WithOne().HasForeignKey<WhatsAppConnection>(c => c.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WhatsAppMessage>().HasOne<Workspace>().WithMany().HasForeignKey(m => m.WorkspaceId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<UserSession>(e =>
        {
            e.Property(s => s.UserId).HasMaxLength(450);
            e.Property(s => s.DeviceId).HasMaxLength(64);
            e.Property(s => s.UserAgent).HasMaxLength(256);
            e.HasIndex(s => s.UserId);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        VisitorModel.Configure(b);
    }

    static void Record<T>(ModelBuilder b, Action<EntityTypeBuilder<T>> configure)
        where T : WorkspaceRecord
    {
        b.Entity<T>(e =>
        {
            e.HasKey(r => new { r.WorkspaceId, r.Id });
            e.Property(r => r.Id).HasMaxLength(64);
            e.HasOne<Workspace>().WithMany().HasForeignKey(r => r.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            // [Precision] on a property wins over the 2-decimal default (money
            // keeps 4 decimals so split payments add up exactly).
            foreach (var p in typeof(T).GetProperties())
                if (p.GetCustomAttributes(typeof(PrecisionAttribute), true).FirstOrDefault()
                    is PrecisionAttribute precision)
                    e.Property(p.Name).HasPrecision(precision.Precision, precision.Scale ?? 0);
            configure(e);
        });
    }
}

/// <summary>Stores a small list as one JSON column.</summary>
public static class JsonColumn
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Write<T>(List<T> value) => JsonSerializer.Serialize(value, Options);

    public static List<T> Read<T>(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<T>>(json, Options) ?? [];

    public static PropertyBuilder<List<T>> AsJson<T>(this PropertyBuilder<List<T>> property) =>
        property
            .HasConversion(
                v => Write(v),
                s => Read<T>(s),
                new ValueComparer<List<T>>(
                    (a, c) => Write(a ?? new List<T>()) == Write(c ?? new List<T>()),
                    v => Write(v).GetHashCode(),
                    v => Read<T>(Write(v))))
            .HasColumnType("nvarchar(max)")
            .IsRequired();
}
