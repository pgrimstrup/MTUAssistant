using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MTU.Core.Data;

/// <summary>core-data.dat: the campaign-agnostic data every campaign shares, edited more often than
/// charted space: the Supply Catalog, Cover Protection and animals. Campaign files refer to its
/// rows by ID without foreign keys, so deletions are cascaded by <see cref="CampaignDatabases"/>.</summary>
public class CoreDataDbContext(DbContextOptions<CoreDataDbContext> options)
    : DataFileContext(options)
{
    public DbSet<EquipmentItem> Equipment => Set<EquipmentItem>();
    public DbSet<CoverProtection> CoverProtections => Set<CoverProtection>();
    public DbSet<AnimalEntity> Animals => Set<AnimalEntity>();
    public DbSet<AnimalAttackEntity> AnimalAttacks => Set<AnimalAttackEntity>();
    public DbSet<AnimalSkillEntity> AnimalSkills => Set<AnimalSkillEntity>();
    public DbSet<AnimalInjuryToleranceEntity> AnimalInjuryTolerances =>
        Set<AnimalInjuryToleranceEntity>();

    public static DbContextOptions<CoreDataDbContext> Options(string path) =>
        new DbContextOptionsBuilder<CoreDataDbContext>()
            .UseSqlite(MtuDataPaths.ConnectionString(path))
            .Options;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<CoverProtection>()
            .Property(c => c.Name)
            .UseCollation("NOCASE")
            .HasMaxLength(120);
        modelBuilder.Entity<CoverProtection>().HasIndex(c => c.Name).IsUnique();
        modelBuilder
            .Entity<CoverProtection>()
            .ToTable(t =>
            {
                t.HasCheckConstraint("CK_CoverProtections_Protection", "Protection >= 0");
                t.HasCheckConstraint("CK_CoverProtections_Hits", "Hits > 0");
            });
        modelBuilder.Entity<CoverProtection>().HasData(CoverProtectionDefaults.Items);

        modelBuilder.Entity<EquipmentItem>().Ignore(e => e.Summary);
        modelBuilder
            .Entity<EquipmentItem>()
            .HasIndex(e => new
            {
                e.Kind,
                e.Name,
                e.Tl,
            })
            .IsUnique();

        modelBuilder.Entity<AnimalEntity>(e =>
        {
            e.Property(a => a.Speed).HasDefaultValue(6);
            e.HasIndex(a => a.Name);
        });
        modelBuilder.Entity<AnimalAttackEntity>(e =>
        {
            e.HasOne(a => a.Animal)
                .WithMany()
                .HasForeignKey(a => a.AnimalId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AnimalSkillEntity>(e =>
        {
            e.HasOne(s => s.Animal)
                .WithMany()
                .HasForeignKey(s => s.AnimalId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Property(s => s.Name).UseCollation("NOCASE");
            e.HasIndex(s => new { s.AnimalId, s.Name }).IsUnique();
        });
        modelBuilder.Entity<AnimalInjuryToleranceEntity>(e =>
        {
            e.HasOne(t => t.Animal)
                .WithMany()
                .HasForeignKey(t => t.AnimalId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(t => new { t.AnimalId, t.Sequence });
        });
    }
}

/// <summary>Used by the EF tooling (dotnet ef migrations ... --context CoreDataDbContext) only.</summary>
public class CoreDataDbContextFactory : IDesignTimeDbContextFactory<CoreDataDbContext>
{
    public CoreDataDbContext CreateDbContext(string[] args) =>
        new(CoreDataDbContext.Options(MtuDataPaths.Default.CoreDataPath));
}
