using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

/// <summary>charted-space.dat: the sectors, subsectors, systems, allegiances, borders and routes
/// collected from Traveller Map. Shared by every campaign and kept in the repository. Only a
/// sector data refresh writes to it.</summary>
public class ChartedSpaceDbContext(DbContextOptions<ChartedSpaceDbContext> options)
    : DbContext(options)
{
    public DbSet<SectorRefreshState> SectorRefreshState => Set<SectorRefreshState>();
    public DbSet<SectorEntity> Sectors => Set<SectorEntity>();
    public DbSet<SectorNameEntity> SectorNames => Set<SectorNameEntity>();
    public DbSet<SubsectorEntity> Subsectors => Set<SubsectorEntity>();
    public DbSet<AllegianceEntity> Allegiances => Set<AllegianceEntity>();
    public DbSet<BorderEntity> Borders => Set<BorderEntity>();
    public DbSet<RouteEntity> Routes => Set<RouteEntity>();
    public DbSet<SystemEntity> Systems => Set<SystemEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SectorEntity>(e =>
        {
            e.HasIndex(s => new
                {
                    s.Milieu,
                    s.X,
                    s.Y,
                })
                .IsUnique();
            e.HasIndex(s => s.Name);
            e.HasMany(s => s.Names)
                .WithOne(n => n.Sector)
                .HasForeignKey(n => n.SectorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(s => s.Subsectors)
                .WithOne(n => n.Sector)
                .HasForeignKey(n => n.SectorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(s => s.Allegiances)
                .WithOne(n => n.Sector)
                .HasForeignKey(n => n.SectorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(s => s.Borders)
                .WithOne(n => n.Sector)
                .HasForeignKey(n => n.SectorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(s => s.Routes)
                .WithOne(n => n.Sector)
                .HasForeignKey(n => n.SectorId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasMany(s => s.Systems)
                .WithOne(n => n.Sector)
                .HasForeignKey(n => n.SectorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder
            .Entity<SubsectorEntity>()
            .HasIndex(s => new { s.SectorId, s.Letter })
            .IsUnique();
        modelBuilder
            .Entity<AllegianceEntity>()
            .HasIndex(a => new { a.SectorId, a.Code })
            .IsUnique();
        modelBuilder.Entity<SystemEntity>(e =>
        {
            e.HasIndex(s => new { s.SectorId, s.Hex }).IsUnique();
            e.HasIndex(s => s.Name);
        });
    }
}
