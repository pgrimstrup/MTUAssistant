using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

/// <summary>core-data.dat: the bestiary, the equipment catalogue and the cover table. Shared by
/// every campaign and kept in the repository. Only adding, editing or deleting one of its records
/// writes to it.</summary>
public class CoreDataDbContext(DbContextOptions<CoreDataDbContext> options) : DbContext(options)
{
    public DbSet<AnimalEntity> Animals => Set<AnimalEntity>();
    public DbSet<AnimalAttackEntity> AnimalAttacks => Set<AnimalAttackEntity>();
    public DbSet<AnimalSkillEntity> AnimalSkills => Set<AnimalSkillEntity>();
    public DbSet<AnimalInjuryToleranceEntity> AnimalInjuryTolerances =>
        Set<AnimalInjuryToleranceEntity>();
    public DbSet<EquipmentItem> Equipment => Set<EquipmentItem>();
    public DbSet<CoverProtection> CoverProtections => Set<CoverProtection>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AnimalEntity>().Property(a => a.Speed).HasDefaultValue(6);
        modelBuilder.Entity<AnimalEntity>().HasIndex(a => a.Name);
        modelBuilder
            .Entity<AnimalAttackEntity>()
            .HasOne(a => a.Animal)
            .WithMany()
            .HasForeignKey(a => a.AnimalId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder
            .Entity<AnimalSkillEntity>()
            .HasOne(s => s.Animal)
            .WithMany()
            .HasForeignKey(s => s.AnimalId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<AnimalSkillEntity>().Property(s => s.Name).UseCollation("NOCASE");
        modelBuilder
            .Entity<AnimalSkillEntity>()
            .HasIndex(s => new { s.AnimalId, s.Name })
            .IsUnique();
        modelBuilder
            .Entity<AnimalInjuryToleranceEntity>()
            .HasOne(t => t.Animal)
            .WithMany()
            .HasForeignKey(t => t.AnimalId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder
            .Entity<AnimalInjuryToleranceEntity>()
            .HasIndex(t => new { t.AnimalId, t.Sequence });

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
    }
}
