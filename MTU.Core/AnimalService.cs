using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public static class AnimalTypes
{
    public static readonly string[] All = ["Herbivore", "Omnivore", "Carnivore", "Scavenger"];

    public static string Normalize(string type) =>
        type switch
        {
            "Herbivores" => "Herbivore",
            "Omnivores" => "Omnivore",
            "Carnivores" => "Carnivore",
            "Scavengers" => "Scavenger",
            _ => type,
        };

    public static readonly string[] Behaviours =
    [
        "Carrion-Eater",
        "Chaser",
        "Eater",
        "Filter",
        "Gatherer",
        "Grazer",
        "Hunter",
        "Hijacker",
        "Intimidator",
        "Killer",
        "Intermittent",
        "Pouncer",
        "Reducer",
        "Siren",
        "Trapper",
    ];
}

public sealed record NaturalAttack(string Name, string Damage)
{
    public static string FormatDamage(string damage) =>
        System.Text.RegularExpressions.Regex.Replace(
            System
                .Text.RegularExpressions.Regex.Replace(damage.Trim(), @"\s+", "")
                .ToUpperInvariant(),
            @"D6(?!\d)",
            "D"
        );
}

/// <summary>An animal or creature of the shared bestiary. Character carries what an animal has in
/// common with a character: its Id (the animal's own Id in core-data.dat), name, speed, token,
/// skills and Injury Tolerance.</summary>
public sealed record Animal(
    Character Character,
    int Hits,
    string AnimalType,
    string Behaviour,
    string Traits,
    IReadOnlyList<NaturalAttack> NaturalAttacks,
    string Description = ""
);

/// <summary>The bestiary in core-data.dat, shared by every campaign.</summary>
public sealed class AnimalService(CoreDataStore core, CampaignStore campaign)
{
    public async Task<IReadOnlyList<Animal>> ListAsync()
    {
        await using var db = core.Read();
        return await LoadAsync(db, db.Animals);
    }

    /// <summary>The animals with the given Ids, by Id. An Id that is no longer in the bestiary is
    /// simply not returned.</summary>
    internal static async Task<Dictionary<int, Animal>> FindAsync(
        CoreDataStore core,
        IEnumerable<int> ids
    )
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0)
            return [];
        await using var db = core.Read();
        return (await LoadAsync(db, db.Animals.Where(a => wanted.Contains(a.Id)))).ToDictionary(a =>
            a.Character.Id
        );
    }

    private static async Task<Animal[]> LoadAsync(
        CoreDataDbContext db,
        IQueryable<AnimalEntity> animals
    )
    {
        var rows = await animals
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .ThenBy(a => a.Id)
            .ToArrayAsync();
        var ids = rows.Select(a => a.Id).ToArray();
        var skills = (
            await db
                .AnimalSkills.AsNoTracking()
                .Where(s => ids.Contains(s.AnimalId))
                .OrderBy(s => s.Name)
                .Select(s => new CharacterSkill(s.Id, s.AnimalId, s.Name, s.Level))
                .ToArrayAsync()
        ).ToLookup(s => s.CharacterId);
        var attacks = (
            await db
                .AnimalAttacks.AsNoTracking()
                .Where(a => ids.Contains(a.AnimalId))
                .OrderBy(a => a.Id)
                .ToArrayAsync()
        ).ToLookup(a => a.AnimalId);
        var tolerances = (
            await db
                .AnimalInjuryTolerances.AsNoTracking()
                .Where(t => ids.Contains(t.AnimalId))
                .OrderBy(t => t.AnimalId)
                .ThenBy(t => t.Sequence)
                .ThenBy(t => t.Id)
                .Select(t => new { t.AnimalId, t.Tolerance })
                .ToArrayAsync()
        ).ToLookup(t => t.AnimalId, t => t.Tolerance);
        return rows.Select(a => new Animal(
                new Character(
                    a.Id,
                    "",
                    a.Name,
                    "Animal",
                    "",
                    0,
                    a.TokenImage,
                    skills[a.Id].ToArray(),
                    false,
                    [],
                    false,
                    tolerances[a.Id].ToArray(),
                    a.Speed
                ),
                a.Hits,
                AnimalTypes.Normalize(a.AnimalType),
                a.Behaviour,
                a.Traits,
                attacks[a.Id]
                    .Select(n => new NaturalAttack(n.Name, NaturalAttack.FormatDamage(n.Damage)))
                    .ToArray(),
                a.Description
            ))
            .ToArray();
    }

    /// <summary>Returns the saved animal's Id, which is new when its Id was 0. Skills and natural
    /// attacks are replaced by those on the record given.</summary>
    public async Task<int> SaveAsync(Animal animal)
    {
        InjuryToleranceRules.Validate(animal.Character.InjuryTolerances);
        var name = animal.Character.Name.Trim();
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter an animal name of up to 120 characters.");
        if (animal.Hits < 1)
            throw new ArgumentException("Hits must be at least 1.");
        if (!AnimalTypes.All.Contains(AnimalTypes.Normalize(animal.AnimalType)))
            throw new ArgumentException("Select a valid animal type.");
        if (!AnimalTypes.Behaviours.Contains(animal.Behaviour))
            throw new ArgumentException("Select a valid behaviour.");
        if (animal.Character.Speed < 0)
            throw new ArgumentException("Speed must be zero or greater.");
        if (
            animal.Character.TokenImage is { } image
            && (image.Length > CharacterToken.MaxBytes || CharacterToken.ContentType(image) is null)
        )
            throw new ArgumentException("Choose a PNG, JPEG, GIF or WebP image up to 2 MB.");
        if (
            animal.Traits.Length > 1000
            || animal.NaturalAttacks.Any(a =>
                string.IsNullOrWhiteSpace(a.Name)
                || a.Name.Length > 120
                || string.IsNullOrWhiteSpace(a.Damage)
                || a.Damage.Length > 120
            )
        )
            throw new ArgumentException("Enter valid natural attack names and damage values.");
        var skills = (animal.Character.Skills ?? [])
            .Select(s => s with { Name = s.Name.Trim() })
            .ToArray();
        if (
            skills.Any(s => s.Name.Length is 0 or > 120 || s.Level < 0)
            || skills.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                != skills.Length
        )
            throw new ArgumentException("Skills must have distinct names and nonnegative ranks.");
        await using var db = core.Write();
        await using var tx = await db.Database.BeginTransactionAsync();
        AnimalEntity entity;
        if (animal.Character.Id == 0)
        {
            entity = new AnimalEntity();
            db.Animals.Add(entity);
        }
        else
        {
            entity =
                await db.Animals.SingleOrDefaultAsync(a => a.Id == animal.Character.Id)
                ?? throw new ArgumentException("This animal no longer exists.");
            db.AnimalSkills.RemoveRange(
                await db.AnimalSkills.Where(s => s.AnimalId == entity.Id).ToArrayAsync()
            );
            db.AnimalAttacks.RemoveRange(
                await db.AnimalAttacks.Where(a => a.AnimalId == entity.Id).ToArrayAsync()
            );
            db.AnimalInjuryTolerances.RemoveRange(
                await db.AnimalInjuryTolerances.Where(t => t.AnimalId == entity.Id).ToArrayAsync()
            );
        }
        entity.Name = name;
        entity.Speed = animal.Character.Speed;
        entity.TokenImage = animal.Character.TokenImage;
        entity.Hits = animal.Hits;
        entity.AnimalType = AnimalTypes.Normalize(animal.AnimalType);
        entity.Behaviour = animal.Behaviour;
        entity.Traits = animal.Traits.Trim();
        entity.Description = animal.Description;
        foreach (var skill in skills)
            db.AnimalSkills.Add(
                new AnimalSkillEntity
                {
                    Animal = entity,
                    Name = skill.Name,
                    Level = skill.Level,
                }
            );
        var sequence = 0;
        foreach (var record in InjuryToleranceRules.Normalize(animal.Character.InjuryTolerances))
            db.AnimalInjuryTolerances.Add(
                new AnimalInjuryToleranceEntity
                {
                    Animal = entity,
                    Sequence = ++sequence,
                    Tolerance = record,
                }
            );
        foreach (var attack in animal.NaturalAttacks)
            db.AnimalAttacks.Add(
                new AnimalAttackEntity
                {
                    Animal = entity,
                    Name = attack.Name.Trim(),
                    Damage = NaturalAttack.FormatDamage(attack.Damage),
                }
            );
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return entity.Id;
    }

    public async Task SaveAttacksAsync(int animalId, IReadOnlyList<NaturalAttack> attacks)
    {
        var normalized = attacks
            .Select(a => new NaturalAttack(a.Name.Trim(), NaturalAttack.FormatDamage(a.Damage)))
            .ToArray();
        foreach (var attack in normalized)
        {
            if (attack.Name.Length is 0 or > 120)
                throw new ArgumentException("Enter an attack name of up to 120 characters.");
            if (
                attack.Damage.Length is 0 or > 120
                || !AttackResolution.TryRollDamage(attack.Damage, sides => sides, out _)
            )
                throw new ArgumentException("Enter valid attack damage.");
        }
        await using var db = core.Write();
        await using var tx = await db.Database.BeginTransactionAsync();
        var animal =
            await db.Animals.SingleOrDefaultAsync(a => a.Id == animalId)
            ?? throw new ArgumentException("This animal no longer exists.");
        db.AnimalAttacks.RemoveRange(
            await db.AnimalAttacks.Where(a => a.AnimalId == animalId).ToArrayAsync()
        );
        foreach (var attack in normalized)
            db.AnimalAttacks.Add(
                new AnimalAttackEntity
                {
                    Animal = animal,
                    Name = attack.Name,
                    Damage = attack.Damage,
                }
            );
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task<IReadOnlyList<CharacterSkill>> ListSkillsAsync(int animalId)
    {
        await using var db = core.Read();
        return await db
            .AnimalSkills.Where(s => s.AnimalId == animalId)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new CharacterSkill(s.Id, s.AnimalId, s.Name, s.Level))
            .ToArrayAsync();
    }

    /// <summary>Adds (Id 0) or updates one skill of the animal named by the skill's CharacterId.</summary>
    public async Task SaveSkillAsync(CharacterSkill skill)
    {
        var name = skill.Name?.Trim() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a skill name of up to 120 characters.");
        name = SkillRules.Validate(name, skill.Level);
        await using var db = core.Write();
        if (!await db.Animals.AnyAsync(a => a.Id == skill.CharacterId))
            throw new ArgumentException("This animal no longer exists.");
        if (
            await db.AnimalSkills.AnyAsync(s =>
                s.AnimalId == skill.CharacterId && s.Id != skill.Id && s.Name == name
            )
        )
            throw new ArgumentException("This animal already has a skill with that name.");
        var entity =
            skill.Id == 0
                ? new AnimalSkillEntity { AnimalId = skill.CharacterId }
                : await db.AnimalSkills.SingleAsync(s =>
                    s.Id == skill.Id && s.AnimalId == skill.CharacterId
                );
        if (skill.Id == 0)
            db.AnimalSkills.Add(entity);
        entity.Name = name;
        entity.Level = skill.Level;
        await db.SaveChangesAsync();
    }

    public async Task DeleteSkillAsync(int animalId, int skillId)
    {
        await using var db = core.Write();
        var entity = await db.AnimalSkills.SingleAsync(s =>
            s.Id == skillId && s.AnimalId == animalId
        );
        db.AnimalSkills.Remove(entity);
        await db.SaveChangesAsync();
    }

    /// <summary>Removes an animal from the bestiary, and its tokens from the scenes of the current
    /// campaign. Other campaigns' files aren't opened: there its tokens are dropped the next time
    /// their scene is opened.</summary>
    public async Task DeleteAsync(int animalId)
    {
        await using (var db = core.Write())
        {
            var animal =
                await db.Animals.SingleOrDefaultAsync(a => a.Id == animalId)
                ?? throw new ArgumentException("This animal no longer exists.");
            db.Animals.Remove(animal);
            await db.SaveChangesAsync();
        }
        if (!campaign.HasCampaign)
            return;
        await using var scenes = campaign.Write();
        await scenes.SceneTokens.Where(t => t.AnimalId == animalId).ExecuteDeleteAsync();
    }
}
