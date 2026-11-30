using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public sealed record Character(
    int Id,
    string PlayerName,
    string Name,
    string Race,
    string Upp,
    int NaturalDr,
    byte[]? TokenImage = null,
    IReadOnlyList<CharacterSkill>? Skills = null,
    bool Inactive = false,
    IReadOnlyList<EquipmentItem>? Equipment = null,
    bool IsNpc = false,
    // Zero or more Injury Tolerance records; the ones matching an attack stack.
    IReadOnlyList<InjuryTolerance>? InjuryTolerances = null,
    int Speed = 6,
    string Description = "",
    int Birthday = 1,
    IReadOnlyList<CareerTerm>? Career = null,
    // Metres the character can see by its own means when clearing fog by line of sight.
    int VisualDistance = 0
);

/// <summary>How many entries each tab of a character sheet holds.</summary>
public sealed record CharacterRecordCounts(int Career, int Skills, int Armour, int Weapons);

public sealed record CharacterSkill(int Id, int CharacterId, string Name, int Level);

public sealed record StewardModifier(int? Value, bool HasSkill, IReadOnlyList<string> MissingInt);

/// <summary>The current campaign's Travellers, and the character data that Patrons and Enemies
/// share with them.</summary>
public sealed class CharacterService(CampaignStore campaign, CoreDataStore core)
{
    public async Task<IReadOnlyList<Character>> ListAsync(
        bool npcs = false,
        bool equippedOnly = false
    )
    {
        await using var db = campaign.Read();
        var characters = await db
            .Characters.AsNoTracking()
            .Where(t => t.IsNpc == npcs)
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Select(t => new Character(
                t.Id,
                t.PlayerName,
                t.Name,
                t.Race,
                t.Upp,
                t.NaturalDr,
                t.TokenImage,
                null,
                t.Inactive,
                null,
                t.IsNpc,
                null,
                t.Speed,
                t.Description,
                t.Birthday,
                null,
                t.VisualDistance
            ))
            .ToArrayAsync();
        var career = (
            await db
                .CareerTerms.AsNoTracking()
                .Where(t => t.Character.IsNpc == npcs)
                .OrderBy(t => t.Sequence)
                .ThenBy(t => t.Id)
                .ToArrayAsync()
        ).ToLookup(t => t.CharacterId);
        var skills = await db
            .CharacterSkills.AsNoTracking()
            .Where(s => s.Character.IsNpc == npcs)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
            .ToArrayAsync();
        var byCharacter = skills.ToLookup(s => s.CharacterId);
        var owned = await db
            .CharacterEquipment.AsNoTracking()
            .Where(e => e.Character.IsNpc == npcs && (!equippedOnly || e.Equipped))
            .Select(e => new { e.CharacterId, e.EquipmentId })
            .ToArrayAsync();
        // The catalogue is in core-data.dat, so the two are joined here.
        var catalogue = await EquipmentCatalogue.FindAsync(core, owned.Select(e => e.EquipmentId));
        var byEquipment = owned
            .Where(e => catalogue.ContainsKey(e.EquipmentId))
            .Select(e => new { e.CharacterId, Equipment = catalogue[e.EquipmentId] })
            .OrderBy(e => e.Equipment, EquipmentCatalogue.Order)
            .ToLookup(e => e.CharacterId, e => e.Equipment.Copy());
        var tolerances = await InjuryToleranceStore.LoadAsync(
            db.CharacterInjuryTolerances.Where(t => t.Character.IsNpc == npcs)
        );
        return characters
            .Select(t =>
                t with
                {
                    Skills = byCharacter[t.Id].ToArray(),
                    Equipment = byEquipment[t.Id].ToArray(),
                    Career = CareerService.Numbered(career[t.Id]),
                    InjuryTolerances = tolerances[t.Id].ToArray(),
                }
            )
            .ToArray();
    }

    public async Task<(int Rank, int? SocDm)> MailModifiersAsync()
    {
        await using var db = campaign.Read();
        var characters = await db
            .Characters.AsNoTracking()
            .Where(t => !t.Inactive && !t.IsNpc)
            .Select(t => new { t.Id, t.Upp })
            .ToArrayAsync();
        var career = (
            await db
                .CareerTerms.AsNoTracking()
                .Where(t => !t.Character.Inactive && !t.Character.IsNpc)
                .OrderBy(t => t.Sequence)
                .ThenBy(t => t.Id)
                .ToArrayAsync()
        ).ToLookup(t => t.CharacterId);
        // The highest Naval or Scout rank is worked out from each Traveller's career terms.
        var rank = characters
            .Select(t => CareerService.Numbered(career[t.Id]))
            .Select(terms =>
                Math.Max(
                    CareerRules.HighestRank(terms, "Navy"),
                    CareerRules.HighestRank(terms, "Scout")
                )
            )
            .DefaultIfEmpty(0)
            .Max();
        var soc = characters.Select(t => SocialDm(t.Upp)).Where(dm => dm.HasValue).Max();
        return (rank, soc);
    }

    public static int? SocialDm(string? upp) => CharacteristicDm(upp, 5);

    public static int? IntelligenceDm(string? upp) => CharacteristicDm(upp, 3);

    public static int SkillDm(Character character, string requiredSkill) =>
        SkillRules.Dm(character.Skills ?? [], requiredSkill);

    public static int? EducationDm(string? upp) => CharacteristicDm(upp, 4);

    public static int? TradingModifier(IEnumerable<Character> characters, string mode)
    {
        if (mode is not ("Broker" or "Streetwise"))
            throw new ArgumentException("Unknown trading mode", nameof(mode));
        return characters
            .Where(t => !t.Inactive && !t.IsNpc)
            .Select(t =>
            {
                var intelligence = IntelligenceDm(t.Upp) ?? 0;
                var education = EducationDm(t.Upp) ?? 0;
                var skill = SkillDm(t, mode);
                return (int?)(skill + Math.Max(intelligence, education));
            })
            .Max();
    }

    private static int? CharacteristicDm(string? upp, int index)
    {
        var profile = upp?.Trim().ToUpperInvariant() ?? "";
        if (profile.Length <= index)
            return null;
        var score = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ".IndexOf(profile[index]);
        return score switch
        {
            < 0 => null,
            0 => -3,
            <= 2 => -2,
            <= 5 => -1,
            <= 8 => 0,
            <= 11 => 1,
            <= 14 => 2,
            _ => 3,
        };
    }

    public async Task<StewardModifier> StewardModifierAsync()
    {
        var active = (await ListAsync()).Where(t => !t.Inactive && !t.IsNpc).ToArray();
        var trained = active
            .Where(t =>
                (t.Skills ?? []).Any(s =>
                    s.Name.Equals("Steward", StringComparison.OrdinalIgnoreCase)
                )
            )
            .ToArray();
        var hasSkill = trained.Length > 0;
        var candidates = hasSkill ? trained : active;
        var missing = candidates
            .Where(t => IntelligenceDm(t.Upp) is null)
            .Select(t => t.Name)
            .ToArray();
        var best = candidates
            .Select(t =>
                IntelligenceDm(t.Upp) is { } dm ? (int?)(SkillDm(t, "Steward") + dm) : null
            )
            .Max();
        return new(best, hasSkill, missing);
    }

    /// <summary>Returns the saved Traveller's ID, which is new when character.Id was 0.</summary>
    public async Task<int> SaveAsync(Character character)
    {
        InjuryToleranceRules.Validate(character.InjuryTolerances);
        if (character.Speed < 0)
            throw new ArgumentException("Speed must be zero or greater.");
        LineOfSight.Validate(character.VisualDistance, "Light");
        var name = character.Name?.Trim() ?? "";
        var player = character.PlayerName?.Trim() ?? "";
        var race = character.Race?.Trim() ?? "";
        var upp = character.Upp?.Trim().ToUpperInvariant() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a Traveller name of up to 120 characters.");
        if (player.Length > 120 || race.Length > 120 || upp.Length > 40)
            throw new ArgumentException("One of the text fields is too long.");
        if (character.NaturalDr < 0)
            throw new ArgumentException("Natural DR must be zero or greater.");
        if (character.Birthday is < 1 or > CharacterAge.DaysInYear)
            throw new ArgumentException("Birthday must be a day of the year from 1 to 365.");
        if (
            character.TokenImage is { } image
            && (image.Length > CharacterToken.MaxBytes || CharacterToken.ContentType(image) is null)
        )
            throw new ArgumentException("Choose a PNG, JPEG, GIF or WebP image up to 2 MB.");
        await using var db = campaign.Write();
        var entity =
            character.Id == 0
                ? new CharacterEntity()
                : await db.Characters.SingleAsync(t => t.Id == character.Id && !t.IsNpc);
        if (character.Id == 0)
            db.Characters.Add(entity);
        entity.PlayerName = player;
        entity.Name = name;
        entity.Description = character.Description;
        entity.Race = race;
        entity.Upp = upp;
        entity.Birthday = character.Birthday;
        entity.NaturalDr = character.NaturalDr;
        await InjuryToleranceStore.ReplaceAsync(db, entity, character.InjuryTolerances);
        entity.Speed = character.Speed;
        entity.VisualDistance = character.VisualDistance;
        entity.TokenImage = character.TokenImage;
        entity.Inactive = character.Inactive;
        await db.SaveChangesAsync();
        return entity.Id;
    }

    /// <summary>Counts a Traveller's or NPC's career terms, skills, armour and weapons for the
    /// tab badges of the character sheet. A character that isn't in the campaign counts as empty.</summary>
    public async Task<CharacterRecordCounts> RecordCountsAsync(int characterId)
    {
        await using var db = campaign.Read();
        if (!await db.Characters.AnyAsync(c => c.Id == characterId))
            return new(0, 0, 0, 0);
        var career = await db.CareerTerms.CountAsync(t => t.CharacterId == characterId);
        var skills = await db.CharacterSkills.CountAsync(s => s.CharacterId == characterId);
        var owned = await db
            .CharacterEquipment.Where(e => e.CharacterId == characterId)
            .Select(e => e.EquipmentId)
            .ToListAsync();
        var kinds = (await EquipmentCatalogue.FindAsync(core, owned)).Values.Select(e => e.Kind);
        return new(
            career,
            skills,
            kinds.Count(k => k == EquipmentKind.Armour),
            kinds.Count(k => k == EquipmentKind.Weapon)
        );
    }

    public async Task<IReadOnlyList<CharacterSkill>> ListSkillsAsync(int characterId)
    {
        await using var db = campaign.Read();
        return await db
            .CharacterSkills.AsNoTracking()
            .Where(s => s.CharacterId == characterId)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
            .ToArrayAsync();
    }

    public async Task SaveSkillAsync(CharacterSkill skill)
    {
        var name = skill.Name?.Trim() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a skill name of up to 120 characters.");
        name = SkillRules.Validate(name, skill.Level);
        await using var db = campaign.Write();
        if (!await db.Characters.AnyAsync(t => t.Id == skill.CharacterId))
            throw new ArgumentException("This Traveller is not in the current campaign.");
        if (
            await db.CharacterSkills.AnyAsync(s =>
                s.CharacterId == skill.CharacterId && s.Id != skill.Id && s.Name == name
            )
        )
            throw new ArgumentException("This Traveller already has a skill with that name.");
        var entity =
            skill.Id == 0
                ? new CharacterSkillEntity { CharacterId = skill.CharacterId }
                : await db.CharacterSkills.SingleAsync(s =>
                    s.Id == skill.Id && s.CharacterId == skill.CharacterId
                );
        if (skill.Id == 0)
            db.CharacterSkills.Add(entity);
        entity.Name = name;
        entity.Level = skill.Level;
        await db.SaveChangesAsync();
    }

    public async Task DeleteSkillAsync(int characterId, int skillId)
    {
        await using var db = campaign.Write();
        var entity = await db.CharacterSkills.SingleAsync(s =>
            s.Id == skillId && s.CharacterId == characterId
        );
        db.CharacterSkills.Remove(entity);
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = campaign.Write();
        var entity = await db.Characters.SingleAsync(t => t.Id == id && !t.IsNpc);
        db.Characters.Remove(entity);
        await db.SaveChangesAsync();
    }
}
