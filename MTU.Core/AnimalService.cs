using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

/// <summary>An animal or creature. Animals are shared by every campaign and are not characters,
/// though like characters they have a name, speed, token, skills and Injury Tolerance. A skill's
/// CharacterId is the animal's Id.</summary>
public sealed record Animal(
    int Id,
    string Name,
    int Hits,
    string AnimalType,
    string Behaviour,
    string Traits,
    IReadOnlyList<NaturalAttack> NaturalAttacks,
    string Description = "",
    int Speed = 6,
    byte[]? TokenImage = null,
    IReadOnlyList<CharacterSkill>? Skills = null,
    IReadOnlyList<InjuryTolerance>? InjuryTolerances = null
);

/// <summary>Stores the shared animals in the core data. Deleting one also removes its tokens from
/// every campaign's scenes.</summary>
public sealed class AnimalService(CoreDataDbContext db, CampaignDatabases campaigns)
{
    public async Task<IReadOnlyList<Animal>> ListAsync() =>
        (await LoadAsync(db, null))
            .Values.OrderBy(a => a.Name, StringComparer.Ordinal)
            .ThenBy(a => a.Id)
            .ToArray();

    public async Task<Animal?> GetAsync(int id) =>
        (await LoadAsync(db, [id])).GetValueOrDefault(id);

    /// <summary>The animals with the given IDs (every animal when ids is null), by ID.</summary>
    internal static async Task<Dictionary<int, Animal>> LoadAsync(
        CoreDataDbContext db,
        IReadOnlyCollection<int>? ids
    )
    {
        var rows = await db
            .Animals.AsNoTracking()
            .Where(a => ids == null || ids.Contains(a.Id))
            .ToArrayAsync();
        var found = rows.Select(a => a.Id).ToArray();
        var skills = (
            await db
                .AnimalSkills.AsNoTracking()
                .Where(s => found.Contains(s.AnimalId))
                .OrderBy(s => s.Name)
                .ThenBy(s => s.Id)
                .Select(s => new CharacterSkill(s.Id, s.AnimalId, s.Name, s.Level))
                .ToArrayAsync()
        ).ToLookup(s => s.CharacterId);
        var attacks = (
            await db
                .AnimalAttacks.AsNoTracking()
                .Where(a => found.Contains(a.AnimalId))
                .OrderBy(a => a.Id)
                .ToArrayAsync()
        ).ToLookup(a => a.AnimalId);
        var tolerances = await LoadTolerancesAsync(
            db.AnimalInjuryTolerances.Where(t => found.Contains(t.AnimalId))
        );
        return rows.ToDictionary(
            a => a.Id,
            a => new Animal(
                a.Id,
                a.Name,
                a.Hits,
                AnimalTypes.Normalize(a.AnimalType),
                a.Behaviour,
                a.Traits,
                attacks[a.Id]
                    .Select(n => new NaturalAttack(n.Name, NaturalAttack.FormatDamage(n.Damage)))
                    .ToArray(),
                a.Description,
                a.Speed,
                a.TokenImage,
                skills[a.Id].ToArray(),
                tolerances[a.Id].ToArray()
            )
        );
    }

    /// <summary>Loads animals through a new scope, for the scoped services that work across files.</summary>
    internal static async Task<Dictionary<int, Animal>> LoadAsync(
        IServiceScopeFactory scopes,
        IReadOnlyCollection<int> ids
    )
    {
        if (ids.Count == 0)
            return [];
        await using var scope = scopes.CreateAsyncScope();
        return await LoadAsync(scope.ServiceProvider.GetRequiredService<CoreDataDbContext>(), ids);
    }

    /// <summary>The Injury Tolerance records of the matching rows, grouped by animal in Sequence order.</summary>
    internal static async Task<ILookup<int, InjuryTolerance>> LoadTolerancesAsync(
        IQueryable<AnimalInjuryToleranceEntity> rows
    ) =>
        (
            await rows.AsNoTracking()
                .OrderBy(t => t.AnimalId)
                .ThenBy(t => t.Sequence)
                .ThenBy(t => t.Id)
                .Select(t => new { t.AnimalId, t.Tolerance })
                .ToArrayAsync()
        ).ToLookup(t => t.AnimalId, t => t.Tolerance);

    /// <summary>Returns the saved animal's ID, which is new when its Id was 0. Skills and natural
    /// attacks are replaced by those on the record given.</summary>
    public async Task<int> SaveAsync(Animal animal)
    {
        InjuryToleranceRules.Validate(animal.InjuryTolerances);
        var name = animal.Name.Trim();
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter an animal name of up to 120 characters.");
        if (animal.Hits < 1)
            throw new ArgumentException("Hits must be at least 1.");
        if (!AnimalTypes.All.Contains(AnimalTypes.Normalize(animal.AnimalType)))
            throw new ArgumentException("Select a valid animal type.");
        if (!AnimalTypes.Behaviours.Contains(animal.Behaviour))
            throw new ArgumentException("Select a valid behaviour.");
        if (animal.Speed < 0)
            throw new ArgumentException("Speed must be zero or greater.");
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
        if (
            animal.TokenImage is { } image
            && (image.Length > CharacterToken.MaxBytes || CharacterToken.ContentType(image) is null)
        )
            throw new ArgumentException("Choose a PNG, JPEG, GIF or WebP image up to 2 MB.");
        var skills = (animal.Skills ?? []).Select(s => s with { Name = s.Name.Trim() }).ToArray();
        if (
            skills.Any(s => s.Name.Length is 0 or > 120 || s.Level < 0)
            || skills.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                != skills.Length
        )
            throw new ArgumentException("Skills must have distinct names and nonnegative ranks.");
        await using var tx = await db.Database.BeginTransactionAsync();
        AnimalEntity entity;
        if (animal.Id == 0)
        {
            entity = new AnimalEntity();
            db.Animals.Add(entity);
        }
        else
        {
            entity =
                await db.Animals.SingleOrDefaultAsync(a => a.Id == animal.Id)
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
        entity.Speed = animal.Speed;
        entity.TokenImage = animal.TokenImage;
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
        foreach (var record in InjuryToleranceRules.Normalize(animal.InjuryTolerances))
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
        await using var tx = await db.Database.BeginTransactionAsync();
        var animal =
            await db.Animals.SingleOrDefaultAsync(a => a.Id == animalId)
            ?? throw new ArgumentException("Choose an existing animal.");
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

    public async Task<IReadOnlyList<CharacterSkill>> ListSkillsAsync(int animalId) =>
        await db
            .AnimalSkills.AsNoTracking()
            .Where(s => s.AnimalId == animalId)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new CharacterSkill(s.Id, s.AnimalId, s.Name, s.Level))
            .ToArrayAsync();

    /// <summary>Adds (Id 0) or updates one skill. The skill's CharacterId is the animal's Id.</summary>
    public async Task SaveSkillAsync(CharacterSkill skill)
    {
        var name = skill.Name?.Trim() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a skill name of up to 120 characters.");
        name = SkillRules.Validate(name, skill.Level);
        if (!await db.Animals.AnyAsync(a => a.Id == skill.CharacterId))
            throw new ArgumentException("Choose an existing animal.");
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
        var entity = await db.AnimalSkills.SingleAsync(s =>
            s.Id == skillId && s.AnimalId == animalId
        );
        db.AnimalSkills.Remove(entity);
        await db.SaveChangesAsync();
    }

    /// <summary>Deletes an animal from the core data and its tokens from every campaign.</summary>
    public async Task DeleteAsync(int animalId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var animal =
            await db.Animals.SingleOrDefaultAsync(a => a.Id == animalId)
            ?? throw new ArgumentException("Choose an existing animal.");
        db.Animals.Remove(animal);
        await db.SaveChangesAsync();
        await campaigns.AnimalDeletedAsync(animalId);
        await tx.CommitAsync();
    }
}
