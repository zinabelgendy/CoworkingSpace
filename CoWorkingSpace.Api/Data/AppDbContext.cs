using CoWorkingSpace.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Space> Spaces => Set<Space>();
    public DbSet<VirtualService> VirtualServices => Set<VirtualService>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<VisitItem> VisitItems => Set<VisitItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<DrawerEntry> DrawerEntries => Set<DrawerEntry>();
    public DbSet<OpeningHour> OpeningHours => Set<OpeningHour>();
    protected override void ConfigureConventions(ModelConfigurationBuilder b)
        => b.Properties<decimal>().HavePrecision(18, 2);

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Staff>().HasIndex(s => new { s.WorkspaceId, s.PinHash })
            .IsUnique().HasFilter("[PinHash] <> ''");

        // avoids SQL Server "multiple cascade paths" errors
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;

        b.Entity<Customer>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(100);
            e.Property(c => c.PhoneCode).HasMaxLength(8);
            e.Property(c => c.Phone).HasMaxLength(20);
            e.Property(c => c.NameKey).HasMaxLength(200);
            e.Property(c => c.NameSkeleton).HasMaxLength(200);
            e.HasIndex(c => new { c.WorkspaceId, c.PhoneCode, c.Phone }).IsUnique();
        });
    }
}