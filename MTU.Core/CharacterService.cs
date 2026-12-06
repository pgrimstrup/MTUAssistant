using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public sealed record Character(
    int Id,
    int CampaignId,
    string PlayerName,
    string Name,
    string Race,
    string Upp,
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
    int VisualDistance = 0,
    // Filled in by ListAsync. Saving a character ignores them: AugmentService stores Augments.
    IReadOnlyList<Augment>? Augments = null,
    // Psionic Strength, 0 to 33, or null for none. It is not part of the UPP.
    int? Psi = null
)
{
    /// <summary>The UPP with the character's Attribute Augments added to its scores. Upp stays the
    /// stored profile, which is what the sheet edits.</summary>
    public string EffectiveUpp => AugmentRules.EffectiveUpp(Upp, Augments);

    /// <summary>PSI with the character's Attribute Augments for it, or null for no PSI.</summary>
    public int? EffectivePsi => AugmentRules.EffectivePsi(Psi, Augments);
}

/// <summary>How many entries each tab of a character sheet holds.</summary>
public sealed record CharacterRecordCounts(
    int Career,
    int Skills,
    int Armour,
    int Weapons,
    int Augments = 0
);

public sealed record CharacterSkill(int Id, int CharacterId, string Name, int Level);

public sealed record StewardModifier(int? Value, bool HasSkill, IReadOnlyList<string> MissingInt);

/// <summary>Stores the Travellers (and, through <see cref="NpcService"/>, the Patrons and Enemies)
/// of a campaign, in the campaign's own file. Their equipment comes from the shared Supply
/// Catalog in the core data.</summary>
public sealed class CharacterService(CampaignDatabases files, CoreDataDbContext core)
{
    public async Task<IReadOnlyList<Character>> ListAsync(
        int campaignId,
        bool npcs = false,
        bool equippedOnly = false
    )
    {
        if (files.Find(campaignId) is null)
            return [];
        await using var db = files.Open(campaignId);
        var characters = await db
            .Characters.AsNoTracking()
            .Where(t => t.CampaignId == campaignId && t.IsNpc == npcs)
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Select(t => new Character(
                t.Id,
                t.CampaignId,
                t.PlayerName,
                t.Name,
                t.Race,
                t.Upp,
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
                t.VisualDistance,
                null,
                t.Psi
            ))
            .ToArrayAsync();
        var career = (
            await db
                .CareerTerms.AsNoTracking()
                .Where(t => t.Character.CampaignId == campaignId && t.Character.IsNpc == npcs)
                .OrderBy(t => t.Sequence)
                .ThenBy(t => t.Id)
                .ToArrayAsync()
        ).ToLookup(t => t.CharacterId);
        var skills = await db
            .CharacterSkills.AsNoTracking()
            .Where(s => s.Character.CampaignId == campaignId && s.Character.IsNpc == npcs)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
            .ToArrayAsync();
        var byCharacter = skills.ToLookup(s => s.CharacterId);
        var carried = await db
            .CharacterEquipment.AsNoTracking()
            .Where(e =>
                e.Character.CampaignId == campaignId
                && e.Character.IsNpc == npcs
                && (!equippedOnly || e.Equipped)
            )
            .Select(e => new { e.CharacterId, e.EquipmentId })
            .ToArrayAsync();
        var ids = carried.Select(e => e.EquipmentId).Distinct().ToArray();
        var items = await core
            .Equipment.AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id);
        var byEquipment = carried
            .Where(e => items.ContainsKey(e.EquipmentId))
            .Select(e => new { e.CharacterId, Equipment = items[e.EquipmentId] })
            .OrderBy(e => e.Equipment, EquipmentService.CatalogueOrder)
            .ToLookup(e => e.CharacterId, e => e.Equipment);
        var tolerances = await InjuryToleranceStore.LoadAsync(
            db.CharacterInjuryTolerances.Where(t =>
                t.Character.CampaignId == campaignId && t.Character.IsNpc == npcs
            )
        );
        var augments = await AugmentService.LoadAsync(db, characters.Select(t => t.Id).ToArray());
        return characters
            .Select(t =>
                t with
                {
                    Augments = augments[t.Id].ToArray(),
                    Skills = byCharacter[t.Id].ToArray(),
                    Equipment = byEquipment[t.Id].ToArray(),
                    Career = CareerService.Numbered(career[t.Id]),
                    InjuryTolerances = tolerances[t.Id].ToArray(),
                }
            )
            .ToArray();
    }

    public async Task<(int Rank, int? SocDm)> MailModifiersAsync(int campaignId)
    {
        if (files.Find(campaignId) is null)
            return (0, null);
        await using var db = files.Open(campaignId);
        var characters = await db
            .Characters.AsNoTracking()
            .Where(t => t.CampaignId == campaignId && !t.Inactive && !t.IsNpc)
            .Select(t => new { t.Id, t.Upp })
            .ToArrayAsync();
        var career = (
            await db
                .CareerTerms.AsNoTracking()
                .Where(t =>
                    t.Character.CampaignId == campaignId
                    && !t.Character.Inactive
                    && !t.Character.IsNpc
                )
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
        var augments = await AugmentService.LoadAsync(db, characters.Select(t => t.Id).ToArray());
        var soc = characters
            .Select(t => SocialDm(AugmentRules.EffectiveUpp(t.Upp, augments[t.Id])))
            .Where(dm => dm.HasValue)
            .Max();
        return (rank, soc);
    }

    public static int? SocialDm(string? upp) => CharacteristicDm(upp, 5);

    public static int? IntelligenceDm(string? upp) => CharacteristicDm(upp, 3);

    public static int SkillDm(Character character, string requiredSkill) =>
        SkillRules.Dm(character.Skills ?? [], requiredSkill);

    public static int? EducationDm(string? upp) => CharacteristicDm(upp, 4);

    // Trading, Steward and mail DMs use the characteristics with their Attribute Augments, and the
    // Trading and Steward DMs add the Skill Augments for their skill.
    public static int? TradingModifier(IEnumerable<Character> characters, string mode)
    {
        if (mode is not ("Broker" or "Streetwise"))
            throw new ArgumentException("Unknown trading mode", nameof(mode));
        return characters
            .Where(t => !t.Inactive && !t.IsNpc)
            .Select(t =>
            {
                var intelligence = IntelligenceDm(t.EffectiveUpp) ?? 0;
                var education = EducationDm(t.EffectiveUpp) ?? 0;
                var skill = SkillDm(t, mode) + AugmentRules.SkillDm(t.Augments, mode);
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

    public async Task<StewardModifier> StewardModifierAsync(int campaignId)
    {
        var active = (await ListAsync(campaignId)).Where(t => !t.Inactive && !t.IsNpc).ToArray();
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
            .Where(t => IntelligenceDm(t.EffectiveUpp) is null)
            .Select(t => t.Name)
            .ToArray();
        var best = candidates
            .Select(t =>
                IntelligenceDm(t.EffectiveUpp) is { } dm
                    ? (int?)(
                        SkillDm(t, "Steward") + AugmentRules.SkillDm(t.Augments, "Steward") + dm
                    )
                    : null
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
        CharacteristicProfile.ValidatePsi(character.Psi);
        var name = character.Name?.Trim() ?? "";
        var player = character.PlayerName?.Trim() ?? "";
        var race = character.Race?.Trim() ?? "";
        var upp = character.Upp?.Trim().ToUpperInvariant() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a Traveller name of up to 120 characters.");
        if (player.Length > 120 || race.Length > 120 || upp.Length > 40)
            throw new ArgumentException("One of the text fields is too long.");
        if (character.Birthday is < 1 or > CharacterAge.DaysInYear)
            throw new ArgumentException("Birthday must be a day of the year from 1 to 365.");
        if (
            character.TokenImage is { } image
            && (image.Length > CharacterToken.MaxBytes || CharacterToken.ContentType(image) is null)
        )
            throw new ArgumentException("Choose a PNG, JPEG, GIF or WebP image up to 2 MB.");
        if (files.Find(character.CampaignId) is null)
            throw new ArgumentException("The selected campaign no longer exists.");
        await using var db = files.Open(character.CampaignId);
        var entity =
            character.Id == 0
                ? new CharacterEntity { CampaignId = character.CampaignId }
                : await db.Characters.SingleAsync(t =>
                    t.Id == character.Id && t.CampaignId == character.CampaignId && !t.IsNpc
                );
        if (character.Id == 0)
            db.Characters.Add(entity);
        entity.PlayerName = player;
        entity.Name = name;
        entity.Description = character.Description;
        entity.Race = race;
        entity.Upp = upp;
        entity.Psi = character.Psi;
        entity.Birthday = character.Birthday;
        await InjuryToleranceStore.ReplaceAsync(db, entity, character.InjuryTolerances);
        entity.Speed = character.Speed;
        entity.VisualDistance = character.VisualDistance;
        entity.TokenImage = character.TokenImage;
        entity.Inactive = character.Inactive;
        await db.SaveChangesAsync();
        return entity.Id;
    }

    /// <summary>Counts a Traveller's or NPC's career terms, skills, augments, armour and weapons for the
    /// tab badges of the character sheet. A character from another campaign counts as empty.</summary>
    public async Task<CharacterRecordCounts> RecordCountsAsync(int campaignId, int characterId)
    {
        if (files.Find(campaignId) is null)
            return new(0, 0, 0, 0);
        await using var db = files.Open(campaignId);
        if (!await db.Characters.AnyAsync(c => c.Id == characterId && c.CampaignId == campaignId))
            return new(0, 0, 0, 0);
        var career = await db.CareerTerms.CountAsync(t => t.CharacterId == characterId);
        var skills = await db.CharacterSkills.CountAsync(s => s.CharacterId == characterId);
        var ids = await db
            .CharacterEquipment.Where(e => e.CharacterId == characterId)
            .Select(e => e.EquipmentId)
            .ToListAsync();
        var kinds = await core
            .Equipment.Where(e => ids.Contains(e.Id))
            .Select(e => e.Kind)
            .ToListAsync();
        var augments = await db.CharacterAugments.CountAsync(a => a.CharacterId == characterId);
        return new(
            career,
            skills,
            kinds.Count(k => k == EquipmentKind.Armour),
            kinds.Count(k => k == EquipmentKind.Weapon),
            augments
        );
    }

    public async Task<IReadOnlyList<CharacterSkill>> ListSkillsAsync(
        int campaignId,
        int characterId
    )
    {
        if (files.Find(campaignId) is null)
            return [];
        await using var db = files.Open(campaignId);
        return await db
            .CharacterSkills.AsNoTracking()
            .Where(s => s.CharacterId == characterId && s.Character.CampaignId == campaignId)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
            .ToArrayAsync();
    }

    public async Task SaveSkillAsync(int campaignId, CharacterSkill skill)
    {
        var name = skill.Name?.Trim() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a skill name of up to 120 characters.");
        name = SkillRules.Validate(name, skill.Level);
        if (files.Find(campaignId) is null)
            throw new ArgumentException("This Traveller is not in the current campaign.");
        await using var db = files.Open(campaignId);
        if (
            !await db.Characters.AnyAsync(t =>
                t.Id == skill.CharacterId && t.CampaignId == campaignId
            )
        )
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
                    s.Id == skill.Id
                    && s.CharacterId == skill.CharacterId
                    && s.Character.CampaignId == campaignId
                );
        if (skill.Id == 0)
            db.CharacterSkills.Add(entity);
        entity.Name = name;
        entity.Level = skill.Level;
        await db.SaveChangesAsync();
    }

    public async Task DeleteSkillAsync(int campaignId, int characterId, int skillId)
    {
        await using var db = files.Open(campaignId);
        var entity = await db.CharacterSkills.SingleAsync(s =>
            s.Id == skillId && s.CharacterId == characterId && s.Character.CampaignId == campaignId
        );
        db.CharacterSkills.Remove(entity);
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int campaignId, int id)
    {
        await using var db = files.Open(campaignId);
        var entity = await db.Characters.SingleAsync(t =>
            t.Id == id && t.CampaignId == campaignId && !t.IsNpc
        );
        db.Characters.Remove(entity);
        await db.SaveChangesAsync();
    }
}
