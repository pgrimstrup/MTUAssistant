using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MTU.Core.Data;

/// <summary>One campaign's data file, campaigns\&lt;campaign-slug&gt;.dat. It holds exactly one
/// Campaigns row, and every other row belongs to that campaign. Rows that refer to shared data
/// (equipment, animals, sectors) keep the shared ID without a foreign key, since SQLite cannot
/// enforce keys across files. Open one with <see cref="CampaignDatabases.Open"/>.</summary>
public class CampaignDbContext(DbContextOptions<CampaignDbContext> options)
    : DataFileContext(options)
{
    public DbSet<CampaignEntity> Campaigns => Set<CampaignEntity>();
    public DbSet<SceneEntity> Scenes => Set<SceneEntity>();
    public DbSet<SceneTokenEntity> SceneTokens => Set<SceneTokenEntity>();
    public DbSet<NpcEntity> NPCs => Set<NpcEntity>();
    public DbSet<CharacterEntity> Characters => Set<CharacterEntity>();
    public DbSet<CharacterEquipmentEntity> CharacterEquipment => Set<CharacterEquipmentEntity>();
    public DbSet<CharacterSkillEntity> CharacterSkills => Set<CharacterSkillEntity>();
    public DbSet<CharacterAugmentEntity> CharacterAugments => Set<CharacterAugmentEntity>();
    public DbSet<CareerTermEntity> CareerTerms => Set<CareerTermEntity>();
    public DbSet<CharacterInjuryToleranceEntity> CharacterInjuryTolerances =>
        Set<CharacterInjuryToleranceEntity>();
    public DbSet<TradeMarketEntity> TradeMarkets => Set<TradeMarketEntity>();
    public DbSet<TransportMarketEntity> TransportMarkets => Set<TransportMarketEntity>();
    public DbSet<StarshipEntity> Starships => Set<StarshipEntity>();
    public DbSet<StarshipSystemEntity> StarshipSystems => Set<StarshipSystemEntity>();

    public static DbContextOptions<CampaignDbContext> Options(string path) =>
        new DbContextOptionsBuilder<CampaignDbContext>()
            .UseSqlite(MtuDataPaths.ConnectionString(path))
            .Options;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<CampaignEntity>()
            .HasIndex(c => c.IsActive)
            .IsUnique()
            .HasFilter("\"IsActive\" = 1");

        modelBuilder.Entity<SceneEntity>(e =>
        {
            e.HasOne(s => s.Campaign)
                .WithMany()
                .HasForeignKey(s => s.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<SceneTokenEntity>(e =>
        {
            e.HasKey(t => t.Id);
            e.Property(t => t.IsVisible).HasDefaultValue(true);
            e.HasIndex(t => new
                {
                    t.SceneId,
                    t.CharacterId,
                    t.InstanceNumber,
                })
                .IsUnique();
            e.HasIndex(t => new { t.SceneId, t.CharacterId })
                .IsUnique()
                .HasFilter("\"InstanceNumber\" IS NULL AND \"CharacterId\" IS NOT NULL");
            e.HasIndex(t => new
                {
                    t.SceneId,
                    t.AnimalId,
                    t.InstanceNumber,
                })
                .IsUnique()
                .HasFilter("\"AnimalId\" IS NOT NULL");
            e.HasIndex(t => t.AnimalId);
            e.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_SceneTokens_Position",
                    "(\"Column\" IS NULL AND \"Row\" IS NULL) OR (\"Column\" IS NOT NULL AND \"Row\" IS NOT NULL AND \"Column\" >= 0 AND \"Row\" >= 0)"
                );
                // A token stands for either a character of this campaign or a shared animal.
                t.HasCheckConstraint(
                    "CK_SceneTokens_Subject",
                    "(\"CharacterId\" IS NULL) <> (\"AnimalId\" IS NULL)"
                );
            });
            e.HasOne(t => t.Scene)
                .WithMany()
                .HasForeignKey(t => t.SceneId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(t => t.Character)
                .WithMany()
                .HasForeignKey(t => t.CharacterId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CharacterEntity>(e =>
        {
            e.HasOne(t => t.Campaign)
                .WithMany()
                .HasForeignKey(t => t.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Property(c => c.Speed).HasDefaultValue(6);
            e.Property(c => c.Birthday).HasDefaultValue(1);
            e.HasIndex(t => new { t.CampaignId, t.Name });
        });
        modelBuilder.Entity<NpcEntity>(e =>
        {
            e.HasKey(p => p.CharacterId);
            e.HasOne(p => p.Character)
                .WithOne()
                .HasForeignKey<NpcEntity>(p => p.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CharacterEquipmentEntity>(e =>
        {
            e.HasKey(c => new { c.CharacterId, c.EquipmentId });
            e.Property(c => c.Quantity).HasDefaultValue(1);
            e.HasIndex(c => c.EquipmentId);
            e.HasOne(c => c.Character)
                .WithMany()
                .HasForeignKey(c => c.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CharacterSkillEntity>(e =>
        {
            e.HasOne(s => s.Character)
                .WithMany()
                .HasForeignKey(s => s.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Property(s => s.Name).UseCollation("NOCASE");
            e.HasIndex(s => new { s.CharacterId, s.Name }).IsUnique();
        });
        modelBuilder.Entity<CharacterAugmentEntity>(e =>
        {
            e.HasOne(a => a.Character)
                .WithMany()
                .HasForeignKey(a => a.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(a => a.CharacterId);
        });
        modelBuilder.Entity<CharacterInjuryToleranceEntity>(e =>
        {
            e.HasOne(t => t.Character)
                .WithMany()
                .HasForeignKey(t => t.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(t => new { t.CharacterId, t.Sequence });
        });
        modelBuilder.Entity<CareerTermEntity>(e =>
        {
            e.HasOne(t => t.Character)
                .WithMany()
                .HasForeignKey(t => t.CharacterId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(t => new { t.CharacterId, t.Sequence });
        });

        modelBuilder
            .Entity<TradeMarketEntity>()
            .HasIndex(m => new
            {
                m.Sector,
                m.Hex,
                m.Mode,
            })
            .IsUnique();
        modelBuilder
            .Entity<TransportMarketEntity>()
            .HasIndex(m => new
            {
                m.Sector,
                m.Hex,
                m.Kind,
            })
            .IsUnique();

        modelBuilder.Entity<StarshipEntity>(e =>
        {
            e.HasOne(s => s.Campaign)
                .WithMany()
                .HasForeignKey(s => s.CampaignId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(s => new { s.CampaignId, s.Name });
            // At most one equipped ship per campaign.
            e.HasIndex(s => s.CampaignId)
                .IsUnique()
                .HasFilter("\"Equipped\" = 1")
                .HasDatabaseName("IX_Starships_CampaignId_Equipped");
        });
        modelBuilder.Entity<StarshipSystemEntity>(e =>
        {
            e.HasOne(s => s.Starship)
                .WithMany()
                .HasForeignKey(s => s.StarshipId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(s => new
            {
                s.StarshipId,
                s.Type,
                s.Sequence,
            });
        });
    }
}

/// <summary>Used by the EF tooling (dotnet ef migrations ... --context CampaignDbContext) only.
/// It points at a scratch file, since campaign files are created on demand.</summary>
public class CampaignDbContextFactory : IDesignTimeDbContextFactory<CampaignDbContext>
{
    public CampaignDbContext CreateDbContext(string[] args) =>
        new(
            CampaignDbContext.Options(
                Path.Combine(Path.GetTempPath(), "mtu-design-time-campaign.dat")
            )
        );
}
