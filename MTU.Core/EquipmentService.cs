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

/// <summary>Reads the Equipment catalogue of core-data.dat for the campaign rows that refer to it
/// by Id. An Id that is no longer in the catalogue is simply not returned.</summary>
internal static class EquipmentCatalogue
{
    /// <summary>The order equipment is listed in: armour before weapons, then by name and Tech Level.</summary>
    public static IComparer<EquipmentItem> Order { get; } =
        Comparer<EquipmentItem>.Create(
            (a, b) =>
                a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : string.CompareOrdinal(a.Name, b.Name) is var name and not 0 ? name
                : a.Tl != b.Tl ? a.Tl.CompareTo(b.Tl)
                : a.Id.CompareTo(b.Id)
        );

    public static async Task<Dictionary<int, EquipmentItem>> FindAsync(
        CoreDataStore core,
        IEnumerable<int> ids
    )
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0)
            return [];
        await using var db = core.Read();
        return await db.Equipment.Where(e => wanted.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
    }
}

/// <summary>The shared Equipment catalogue in core-data.dat, and the equipment each character of
/// the current campaign carries.</summary>
public sealed class EquipmentService(CoreDataStore core, CampaignStore campaign)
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

    public async Task<IReadOnlyList<EquipmentItem>> ListAsync()
    {
        await using var db = core.Read();
        return await db
            .Equipment.OrderBy(e => e.Kind)
            .ThenBy(e => e.Name)
            .ThenBy(e => e.Tl)
            .ThenBy(e => e.Id)
            .ToArrayAsync();
    }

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
            value.ProtectionL = value.ProtectionE = value.ProtectionP = value.ProtectionK = null;
            if (
                value.RequiredSkill is not null
                && !WeaponRequiredSkills.Contains(value.RequiredSkill)
            )
                throw new ArgumentException(
                    "Choose Gun Combat, Athletics (Dexterity), or a Melee specialization (except Natural), or leave Required Skill blank."
                );
        }
        await using var db = core.Write();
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

    /// <summary>Removes an item from the catalogue, and from the characters of the current
    /// campaign. Other campaigns' files aren't opened: there the item just stops being listed.</summary>
    public async Task DeleteAsync(int equipmentId)
    {
        await using (var db = core.Write())
        {
            var entity = await db.Equipment.SingleAsync(e => e.Id == equipmentId);
            db.Equipment.Remove(entity);
            await db.SaveChangesAsync();
        }
        if (!campaign.HasCampaign)
            return;
        await using var owners = campaign.Write();
        await owners
            .CharacterEquipment.Where(e => e.EquipmentId == equipmentId)
            .ExecuteDeleteAsync();
    }

    public async Task<IReadOnlyList<EquipmentItem>> ListForCharacterAsync(int characterId) =>
        (await ListDetailsForCharacterAsync(characterId)).Select(d => d.Equipment).ToArray();

    public async Task<IReadOnlyList<CharacterEquipmentDetails>> ListDetailsForCharacterAsync(
        int characterId
    )
    {
        await using var db = campaign.Read();
        await RequireCharacter(db, characterId);
        var entries = await db
            .CharacterEquipment.Where(e => e.CharacterId == characterId)
            .ToArrayAsync();
        var catalogue = await EquipmentCatalogue.FindAsync(
            core,
            entries.Select(e => e.EquipmentId)
        );
        return entries
            .Where(e => catalogue.ContainsKey(e.EquipmentId))
            .Select(e => new CharacterEquipmentDetails
            {
                Equipment = catalogue[e.EquipmentId],
                Quantity = e.Quantity,
                Equipped = e.Equipped,
                Scope = e.Scope,
                TargetingSystem = e.TargetingSystem,
                LaserSight = e.LaserSight,
                HolographicSight = e.HolographicSight,
                Fof = e.Fof,
                Phud = e.Phud,
                SmartTracker = e.SmartTracker,
                XRayOutliningAid = e.XRayOutliningAid,
            })
            .OrderBy(d => d.Equipment, EquipmentCatalogue.Order)
            .ToArray();
    }

    public Task AddToCharacterAsync(int characterId, int equipmentId) =>
        AddToCharacterAsync(
            characterId,
            new CharacterEquipmentDetails { Equipment = new EquipmentItem { Id = equipmentId } }
        );

    public async Task AddToCharacterAsync(int characterId, CharacterEquipmentDetails details)
    {
        var equipment =
            (await EquipmentCatalogue.FindAsync(core, [details.Equipment.Id])).GetValueOrDefault(
                details.Equipment.Id
            ) ?? throw new ArgumentException("Select equipment from the catalogue.");
        await using var db = campaign.Write();
        await RequireCharacter(db, characterId);
        if (
            await db.CharacterEquipment.AnyAsync(e =>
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
        db.CharacterEquipment.Add(entity);
        await db.SaveChangesAsync();
    }

    public async Task SaveCharacterDetailsAsync(int characterId, CharacterEquipmentDetails details)
    {
        var equipment = (
            await EquipmentCatalogue.FindAsync(core, [details.Equipment.Id])
        ).GetValueOrDefault(details.Equipment.Id);
        await using var db = campaign.Write();
        await RequireCharacter(db, characterId);
        var entity =
            await db.CharacterEquipment.SingleOrDefaultAsync(e =>
                e.CharacterId == characterId && e.EquipmentId == details.Equipment.Id
            ) ?? throw new ArgumentException("This Traveller no longer has this equipment.");
        if (equipment is null)
            throw new ArgumentException("This equipment is no longer in the catalogue.");
        ApplyDetails(entity, equipment, details);
        await db.SaveChangesAsync();
    }

    public async Task SetEquippedAsync(int characterId, int equipmentId, bool equipped)
    {
        await using var db = campaign.Write();
        await RequireCharacter(db, characterId);
        var entity =
            await db.CharacterEquipment.SingleOrDefaultAsync(e =>
                e.CharacterId == characterId && e.EquipmentId == equipmentId
            ) ?? throw new ArgumentException("This Traveller no longer has this equipment.");
        entity.Equipped = equipped;
        await db.SaveChangesAsync();
    }

    private static void ApplyDetails(
        CharacterEquipmentEntity entity,
        EquipmentItem equipment,
        CharacterEquipmentDetails details
    )
    {
        if (details.Quantity < 1)
            throw new ArgumentException("Quantity must be at least 1.");
        var supportsAttachments = equipment.Kind == EquipmentKind.Weapon && equipment.Range > 0;
        if (
            !supportsAttachments
            && (
                details.Scope
                || details.TargetingSystem
                || details.LaserSight
                || details.HolographicSight
                || details.Fof
                || details.Phud
                || details.SmartTracker
                || details.XRayOutliningAid
            )
        )
            throw new ArgumentException(
                "Attachments are only available for non-melee weapons (range greater than zero)."
            );
        entity.Quantity = details.Quantity;
        entity.Equipped = details.Equipped;
        entity.Scope = details.Scope;
        entity.TargetingSystem = details.TargetingSystem;
        entity.LaserSight = details.LaserSight;
        entity.HolographicSight = details.HolographicSight;
        entity.Fof = details.Fof;
        entity.Phud = details.Phud;
        entity.SmartTracker = details.SmartTracker;
        entity.XRayOutliningAid = details.XRayOutliningAid;
    }

    public async Task RemoveFromCharacterAsync(int characterId, int equipmentId)
    {
        await using var db = campaign.Write();
        await RequireCharacter(db, characterId);
        var link = await db.CharacterEquipment.SingleAsync(e =>
            e.CharacterId == characterId && e.EquipmentId == equipmentId
        );
        db.CharacterEquipment.Remove(link);
        await db.SaveChangesAsync();
    }

    private static async Task RequireCharacter(CampaignDbContext db, int characterId)
    {
        if (!await db.Characters.AnyAsync(t => t.Id == characterId))
            throw new ArgumentException("This Traveller is not in the current campaign.");
    }
}
