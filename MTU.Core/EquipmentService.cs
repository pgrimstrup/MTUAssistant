using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public enum EquipmentKind
{
    Armour,
    Weapon,
}

public sealed class EquipmentItem
{
    public int Id { get; set; }
    public EquipmentKind Kind { get; set; }
    public string Name { get; set; } = "";
    public int Protection { get; set; }
    public int? ProtectionL { get; set; }
    public int? ProtectionE { get; set; }
    public int? ProtectionP { get; set; }
    public int? ProtectionK { get; set; }
    public int? ProtectionD { get; set; }
    public int Tl { get; set; }
    public int Rad { get; set; }
    public decimal Kg { get; set; }
    public decimal Cost { get; set; }
    public string? RequiredSkill { get; set; }
    public double Range { get; set; }
    public string Damage { get; set; } = "";
    public string Magazine { get; set; } = "";
    public decimal MagCost { get; set; }
    public string Traits { get; set; } = "";
    public string Notes { get; set; } = "";

    public string FormatProtection()
    {
        var parts = new List<string>
        {
            Protection.ToString("+0;-0;+0", CultureInfo.InvariantCulture),
        };
        foreach (
            var (value, type) in new[]
            {
                (ProtectionL, "Lasers"),
                (ProtectionE, "Energy"),
                (ProtectionP, "Psionics"),
                (ProtectionK, "Kinetic"),
                (ProtectionD, "Disintegrators"),
            }
        )
            if (value is { } protection)
                parts.Add(
                    $"{protection.ToString("+0;-0;+0", CultureInfo.InvariantCulture)} vs {type}"
                );
        return string.Join(", ", parts);
    }

    private string SummaryRange() =>
        Range == 0 ? "Melee" : $"{Range.ToString(CultureInfo.InvariantCulture)}m";

    public EquipmentItem Copy() => (EquipmentItem)MemberwiseClone();

    public string Summary =>
        Kind == EquipmentKind.Armour
            ? $"{Name} (DR {Protection.ToString("+0;-0;+0", CultureInfo.InvariantCulture)})"
            : $"{Name} ({string.Join(", ", new[] { SummaryRange(), Damage }.Where(s => !string.IsNullOrWhiteSpace(s)))})";
}

/// <summary>The Supply Catalog, kept in the core data, and the equipment each character carries,
/// kept in the character's campaign file.</summary>
public sealed class EquipmentService(CoreDataDbContext db, CampaignDatabases files)
{
    public static IReadOnlyList<string> WeaponRequiredSkills { get; } =
        CharacterSkillCatalogue
            .Find("Gun Combat")!
            .Specialities.Select(s => $"Gun Combat ({s})")
            .Append("Athletics (Dexterity)")
            .Concat(
                CharacterSkillCatalogue
                    .Find("Melee")!
                    .Specialities.Where(s => s != "Natural")
                    .Select(s => $"Melee ({s})")
            )
            .ToArray();

    public async Task<IReadOnlyList<EquipmentItem>> ListAsync() =>
        await db
            .Equipment.AsNoTracking()
            .OrderBy(e => e.Kind)
            .ThenBy(e => e.Name)
            .ThenBy(e => e.Tl)
            .ThenBy(e => e.Id)
            .ToArrayAsync();

    public async Task<EquipmentItem> SaveAsync(EquipmentItem item)
    {
        var value = item.Copy();
        value.Name = value.Name.Trim();
        value.RequiredSkill = string.IsNullOrWhiteSpace(value.RequiredSkill)
            ? null
            : value.RequiredSkill.Trim();
        value.Damage = value.Damage.Trim();
        value.Magazine = value.Magazine.Trim();
        value.Traits = value.Traits.Trim();
        value.Notes = value.Notes.Trim();
        if (!Enum.IsDefined(value.Kind))
            throw new ArgumentException("Select Armour or Weapon.");
        if (value.Name.Length is 0 or > 120)
            throw new ArgumentException("Enter a name of up to 120 characters.");
        if (
            value.RequiredSkill?.Length > 240
            || value.Damage.Length > 120
            || value.Magazine.Length > 120
            || value.Traits.Length > 1000
            || value.Notes.Length > 4000
        )
            throw new ArgumentException("One of the equipment text fields is too long.");
        if (
            !double.IsFinite(value.Range)
            || value.Range < 0
            || value.Protection < 0
            || value.ProtectionL < 0
            || value.ProtectionE < 0
            || value.ProtectionP < 0
            || value.ProtectionK < 0
            || value.ProtectionD < 0
            || value.Tl < 0
            || value.Rad < 0
            || value.Kg < 0
            || value.Cost < 0
            || value.MagCost < 0
        )
            throw new ArgumentException("Equipment numbers must be zero or greater.");
        if (value.Kind == EquipmentKind.Armour)
        {
            value.Range = 0;
            value.Damage = value.Magazine = value.Traits = "";
            value.MagCost = 0;
            // Level 0 is assumed, so "Vacc Suit 0" is stored as "Vacc Suit".
            var (skill, level) = EquipmentSkillRules.ParseArmourRequirement(value.RequiredSkill);
            value.RequiredSkill = EquipmentSkillRules.FormatArmourRequirement(skill, level);
        }
        else
        {
            value.Protection = value.Rad = 0;
            value.ProtectionL =
                value.ProtectionE =
                value.ProtectionP =
                value.ProtectionK =
                value.ProtectionD =
                    null;
            if (
                value.RequiredSkill is not null
                && !WeaponRequiredSkills.Contains(value.RequiredSkill)
            )
                throw new ArgumentException(
                    "Choose Gun Combat, Athletics (Dexterity), or a Melee specialization (except Natural), or leave Required Skill blank."
                );
        }
        if (
            await db.Equipment.AnyAsync(e =>
                e.Id != value.Id && e.Kind == value.Kind && e.Name == value.Name && e.Tl == value.Tl
            )
        )
            throw new ArgumentException(
                "Equipment with this category, name and tech level already exists."
            );
        var entity =
            value.Id == 0
                ? new EquipmentItem()
                : await db.Equipment.SingleAsync(e => e.Id == value.Id);
        if (value.Id != 0 && entity.Kind != value.Kind)
            throw new ArgumentException("An existing item's category cannot be changed.");
        if (value.Id == 0)
            db.Equipment.Add(entity);
        db.Entry(entity).CurrentValues.SetValues(value);
        await db.SaveChangesAsync();
        return entity.Copy();
    }

    /// <summary>Deletes an item from the Supply Catalog and from every character that carries it,
    /// in every campaign.</summary>
    public async Task DeleteAsync(int equipmentId)
    {
        await using var transaction = await db.BeginWriteTransactionAsync();
        var entity = await db.Equipment.SingleAsync(e => e.Id == equipmentId);
        db.Equipment.Remove(entity);
        await db.SaveChangesAsync();
        await files.EquipmentDeletedAsync(equipmentId);
        await transaction.CommitAsync();
    }

    public async Task<IReadOnlyList<EquipmentItem>> ListForCharacterAsync(
        int campaignId,
        int characterId
    ) =>
        (await ListDetailsForCharacterAsync(campaignId, characterId))
            .Select(e => e.Equipment)
            .ToArray();

    public async Task<IReadOnlyList<CharacterEquipmentDetails>> ListDetailsForCharacterAsync(
        int campaignId,
        int characterId
    )
    {
        await using var campaign = await RequireCharacter(campaignId, characterId);
        var entries = await campaign
            .CharacterEquipment.AsNoTracking()
            .Where(e => e.CharacterId == characterId)
            .ToArrayAsync();
        var items = await ItemsAsync(entries.Select(e => e.EquipmentId));
        return entries
            .Where(e => items.ContainsKey(e.EquipmentId))
            .Select(e => new CharacterEquipmentDetails
            {
                Equipment = items[e.EquipmentId],
                Quantity = e.Quantity,
                Equipped = e.Equipped,
                Scope = e.Scope,
                LaserSight = e.LaserSight,
                HolographicSight = e.HolographicSight,
                Phud = e.Phud,
                SmartTracker = e.SmartTracker,
                XRayOutliningAid = e.XRayOutliningAid,
                Bipod = e.Bipod,
                Gyrostabiliser = e.Gyrostabiliser,
                GyrostabiliserRig = e.GyrostabiliserRig,
                ShoulderStock = e.ShoulderStock,
                Accurate = e.Accurate,
                Deadly = e.Deadly,
                LongRange = e.LongRange,
                Improvised = e.Improvised,
            })
            .OrderBy(e => e.Equipment, CatalogueOrder)
            .ToArray();
    }

    /// <summary>The Supply Catalog's order: by kind, name, tech level and ID.</summary>
    public static IComparer<EquipmentItem> CatalogueOrder { get; } =
        Comparer<EquipmentItem>.Create(
            (a, b) =>
                a.Kind.CompareTo(b.Kind) is var kind and not 0 ? kind
                : string.CompareOrdinal(a.Name, b.Name) is var name and not 0 ? name
                : a.Tl.CompareTo(b.Tl) is var tl and not 0 ? tl
                : a.Id.CompareTo(b.Id)
        );

    /// <summary>The catalogue items with the given IDs, by ID.</summary>
    internal async Task<Dictionary<int, EquipmentItem>> ItemsAsync(IEnumerable<int> ids)
    {
        var wanted = ids.Distinct().ToArray();
        return await db
            .Equipment.AsNoTracking()
            .Where(e => wanted.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id);
    }

    public Task AddToCharacterAsync(int campaignId, int characterId, int equipmentId) =>
        AddToCharacterAsync(
            campaignId,
            characterId,
            new CharacterEquipmentDetails { Equipment = new EquipmentItem { Id = equipmentId } }
        );

    public async Task AddToCharacterAsync(
        int campaignId,
        int characterId,
        CharacterEquipmentDetails details
    )
    {
        await using var campaign = await RequireCharacter(campaignId, characterId);
        var equipment =
            await db
                .Equipment.AsNoTracking()
                .SingleOrDefaultAsync(e => e.Id == details.Equipment.Id)
            ?? throw new ArgumentException("Select equipment from the catalogue.");
        if (
            await campaign.CharacterEquipment.AnyAsync(e =>
                e.CharacterId == characterId && e.EquipmentId == equipment.Id
            )
        )
            throw new ArgumentException(
                "This Traveller already has this equipment. Change its quantity using Options."
            );
        var entity = new CharacterEquipmentEntity
        {
            CharacterId = characterId,
            EquipmentId = equipment.Id,
        };
        ApplyDetails(entity, equipment, details);
        campaign.CharacterEquipment.Add(entity);
        await campaign.SaveChangesAsync();
    }

    public async Task SaveCharacterDetailsAsync(
        int campaignId,
        int characterId,
        CharacterEquipmentDetails details
    )
    {
        await using var campaign = await RequireCharacter(campaignId, characterId);
        var entity = await campaign.CharacterEquipment.SingleOrDefaultAsync(e =>
            e.CharacterId == characterId && e.EquipmentId == details.Equipment.Id
        );
        var equipment = await db
            .Equipment.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == details.Equipment.Id);
        if (entity is null || equipment is null)
            throw new ArgumentException("This Traveller no longer has this equipment.");
        ApplyDetails(entity, equipment, details);
        await campaign.SaveChangesAsync();
    }

    public async Task SetEquippedAsync(
        int campaignId,
        int characterId,
        int equipmentId,
        bool equipped
    )
    {
        await using var campaign = await RequireCharacter(campaignId, characterId);
        var entity =
            await campaign.CharacterEquipment.SingleOrDefaultAsync(e =>
                e.CharacterId == characterId && e.EquipmentId == equipmentId
            ) ?? throw new ArgumentException("This Traveller no longer has this equipment.");
        entity.Equipped = equipped;
        await campaign.SaveChangesAsync();
    }

    private static void ApplyDetails(
        CharacterEquipmentEntity entity,
        EquipmentItem equipment,
        CharacterEquipmentDetails details
    )
    {
        if (details.Quantity < 1)
            throw new ArgumentException("Quantity must be at least 1.");
        // The options are checked against the catalogue item, not the one the caller sent.
        var checkedDetails = new CharacterEquipmentDetails { Equipment = equipment };
        foreach (var option in WeaponOptions.All.Where(o => o.Get(details)))
        {
            if (option.Available(checkedDetails))
                continue;
            throw new ArgumentException(
                option.RangedOnly
                    ? "Attachments are only available for non-melee weapons (range greater than zero)."
                    : "Quality options are only available for weapons."
            );
        }
        entity.Quantity = details.Quantity;
        entity.Equipped = details.Equipped;
        entity.Scope = details.Scope;
        entity.LaserSight = details.LaserSight;
        entity.HolographicSight = details.HolographicSight;
        entity.Phud = details.Phud;
        entity.SmartTracker = details.SmartTracker;
        entity.XRayOutliningAid = details.XRayOutliningAid;
        entity.Bipod = details.Bipod;
        entity.Gyrostabiliser = details.Gyrostabiliser;
        entity.GyrostabiliserRig = details.GyrostabiliserRig;
        entity.ShoulderStock = details.ShoulderStock;
        entity.Accurate = details.Accurate;
        entity.Deadly = details.Deadly;
        entity.LongRange = details.LongRange;
        entity.Improvised = details.Improvised;
    }

    public async Task RemoveFromCharacterAsync(int campaignId, int characterId, int equipmentId)
    {
        await using var campaign = await RequireCharacter(campaignId, characterId);
        var link = await campaign.CharacterEquipment.SingleAsync(e =>
            e.CharacterId == characterId && e.EquipmentId == equipmentId
        );
        campaign.CharacterEquipment.Remove(link);
        await campaign.SaveChangesAsync();
    }

    /// <summary>Opens the campaign's file, checking that the character is in it.</summary>
    private async Task<CampaignDbContext> RequireCharacter(int campaignId, int characterId)
    {
        if (files.Find(campaignId) is null)
            throw new ArgumentException("This Traveller is not in the current campaign.");
        var campaign = files.Open(campaignId);
        if (
            !await campaign.Characters.AnyAsync(t =>
                t.Id == characterId && t.CampaignId == campaignId
            )
        )
        {
            await campaign.DisposeAsync();
            throw new ArgumentException("This Traveller is not in the current campaign.");
        }
        return campaign;
    }
}
