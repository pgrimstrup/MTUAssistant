using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

/// <summary>One campaign's data file: the campaign itself, its Travellers, Patrons and Enemies,
/// Scenes, Starships and markets. The file holds a single campaign, so nothing in it is keyed by
/// campaign. Sectors, equipment and animals are in the shared files and referred to by Id.</summary>
public class CampaignDbContext(DbContextOptions<CampaignDbContext> options) : DbContext(options)
{
    /// <summary>The first migration of every campaign file. A .dat file in the user's folder is
    /// treated as a campaign only when its migration history holds it.</summary>
    public const string BaselineMigration = "20261201020000_CampaignBaseline";

    public DbSet<CampaignEntity> Campaigns => Set<CampaignEntity>();
    public DbSet<SceneEntity> Scenes => Set<SceneEntity>();
    public DbSet<SceneTokenEntity> SceneTokens => Set<SceneTokenEntity>();
    public DbSet<NpcEntity> NPCs => Set<NpcEntity>();
    public DbSet<CharacterEntity> Characters => Set<CharacterEntity>();
    public DbSet<CharacterEquipmentEntity> CharacterEquipment => Set<CharacterEquipmentEntity>();
    public DbSet<CharacterSkillEntity> CharacterSkills => Set<CharacterSkillEntity>();
    public DbSet<CareerTermEntity> CareerTerms => Set<CareerTermEntity>();
    public DbSet<CharacterInjuryToleranceEntity> CharacterInjuryTolerances =>
        Set<CharacterInjuryToleranceEntity>();
    public DbSet<TradeMarketEntity> TradeMarkets => Set<TradeMarketEntity>();
    public DbSet<TransportMarketEntity> TransportMarkets => Set<TransportMarketEntity>();
    public DbSet<StarshipEntity> Starships => Set<StarshipEntity>();
    public DbSet<StarshipSystemEntity> StarshipSystems => Set<StarshipSystemEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SceneTokenEntity>().HasKey(t => t.Id);
        modelBuilder.Entity<SceneTokenEntity>().Property(t => t.IsVisible).HasDefaultValue(true);
        modelBuilder
            .Entity<SceneTokenEntity>()
            .HasIndex(t => new
            {
                t.SceneId,
                t.CharacterId,
                t.InstanceNumber,
            })
            .IsUnique();
        modelBuilder
            .Entity<SceneTokenEntity>()
            .HasIndex(t => new
            {
                t.SceneId,
                t.AnimalId,
                t.InstanceNumber,
            })
            .IsUnique();
        // A Traveller has no instance number and at most one token in a scene.
        modelBuilder
            .Entity<SceneTokenEntity>()
            .HasIndex(t => new { t.SceneId, t.CharacterId })
            .IsUnique()
            .HasFilter("\"InstanceNumber\" IS NULL");
        modelBuilder.Entity<SceneTokenEntity>().HasIndex(t => t.AnimalId);
        modelBuilder
            .Entity<SceneTokenEntity>()
            .ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_SceneTokens_Position",
                    "(\"Column\" IS NULL AND \"Row\" IS NULL) OR (\"Column\" IS NOT NULL AND \"Row\" IS NOT NULL AND \"Column\" >= 0 AND \"Row\" >= 0)"
                );
                // A token is one of the campaign's characters or a shared animal, never both.
                t.HasCheckConstraint(
                    "CK_SceneTokens_Source",
                    "(\"CharacterId\" IS NULL) <> (\"AnimalId\" IS NULL)"
                );
            });
        modelBuilder
            .Entity<SceneTokenEntity>()
            .HasOne(t => t.Scene)
            .WithMany()
            .HasForeignKey(t => t.SceneId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder
            .Entity<SceneTokenEntity>()
            .HasOne(t => t.Character)
            .WithMany()
            .HasForeignKey(t => t.CharacterId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<NpcEntity>().HasKey(p => p.CharacterId);
        modelBuilder
            .Entity<NpcEntity>()
            .HasOne(p => p.Character)
            .WithOne()
            .HasForeignKey<NpcEntity>(p => p.CharacterId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder
            .Entity<CharacterEquipmentEntity>()
            .Property(e => e.Quantity)
            .HasDefaultValue(1);
        modelBuilder
            .Entity<CharacterEquipmentEntity>()
            .HasKey(e => new { e.CharacterId, e.EquipmentId });
        modelBuilder.Entity<CharacterEquipmentEntity>().HasIndex(e => e.EquipmentId);
        modelBuilder
            .Entity<CharacterEquipmentEntity>()
            .HasOne(e => e.Character)
            .WithMany()
            .HasForeignKey(e => e.CharacterId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder
            .Entity<CharacterSkillEntity>()
            .HasOne(s => s.Character)
            .WithMany()
            .HasForeignKey(s => s.CharacterId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CharacterSkillEntity>().Property(s => s.Name).UseCollation("NOCASE");
        modelBuilder
            .Entity<CharacterSkillEntity>()
            .HasIndex(s => new { s.CharacterId, s.Name })
            .IsUnique();
        modelBuilder
            .Entity<CharacterInjuryToleranceEntity>()
            .HasOne(t => t.Character)
            .WithMany()
            .HasForeignKey(t => t.CharacterId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder
            .Entity<CharacterInjuryToleranceEntity>()
            .HasIndex(t => new { t.CharacterId, t.Sequence });
        modelBuilder.Entity<CharacterEntity>().Property(c => c.Speed).HasDefaultValue(6);
        modelBuilder.Entity<CharacterEntity>().Property(c => c.Birthday).HasDefaultValue(1);
        modelBuilder
            .Entity<CareerTermEntity>()
            .HasOne(t => t.Character)
            .WithMany()
            .HasForeignKey(t => t.CharacterId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<CareerTermEntity>().HasIndex(t => new { t.CharacterId, t.Sequence });
        modelBuilder.Entity<CharacterEntity>().HasIndex(t => t.Name);
        modelBuilder
            .Entity<TradeMarketEntity>()
            .HasIndex(m => new
            {
                m.SectorId,
                m.Hex,
                m.Mode,
            })
            .IsUnique();
        modelBuilder
            .Entity<TransportMarketEntity>()
            .HasIndex(m => new
            {
                m.SectorId,
                m.Hex,
                m.Kind,
            })
            .IsUnique();
        modelBuilder.Entity<StarshipEntity>(e =>
        {
            e.HasIndex(s => s.Name);
            // At most one equipped ship in the campaign.
            e.HasIndex(s => s.Equipped).IsUnique().HasFilter("\"Equipped\" = 1");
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
