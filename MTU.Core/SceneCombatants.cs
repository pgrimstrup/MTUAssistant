using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

/// <summary>A combatant of a scene. Id is the token's Id. CharacterId is the campaign character it
/// stands for, or a negative number for a shared animal (see <see cref="SceneActor"/>).</summary>
public sealed record SceneCombatant(
    int Id,
    int CharacterId,
    string Name,
    bool IsNpc,
    bool HasTokenImage,
    bool IsVisible,
    int? Column,
    int? Row,
    string Upp = "",
    int? MilitaryTactics = null,
    string PlayerName = "",
    string Occupation = "",
    int? Tactics = null,
    IReadOnlyList<CharacterSkill>? Skills = null,
    int Speed = 6,
    bool IsAnimal = false,
    string AnimalName = "",
    int AnimalHits = 0,
    string AnimalTraits = "",
    IReadOnlyList<NaturalAttack>? NaturalAttacks = null,
    IReadOnlyList<InjuryTolerance>? InjuryTolerances = null,
    string Race = "",
    // The character's own Visual Distance in metres, for clearing fog by line of sight.
    int VisualDistance = 0
)
{
    public bool OnMap => Column.HasValue && Row.HasValue;
}

public sealed record SceneNpcChoice(
    int CharacterId,
    string Name,
    string Race,
    string Occupation,
    bool IsNpc = true,
    bool IsAnimal = false,
    string AnimalType = "",
    string Behaviour = ""
);

public sealed partial class SceneService
{
    /// <summary>Everyone who can be added to a scene: the campaign's NPCs and active Travellers,
    /// and the animals of the shared bestiary.</summary>
    public async Task<IReadOnlyList<SceneNpcChoice>> NpcChoicesAsync()
    {
        List<SceneNpcChoice> choices;
        await using (var db = campaign.Read())
            choices = await db
                .Characters.Where(c => c.IsNpc || !c.Inactive)
                .Select(c => new SceneNpcChoice(
                    c.Id,
                    c.Name,
                    c.Race,
                    db.NPCs.Where(n => n.CharacterId == c.Id)
                        .Select(n => n.Occupation)
                        .FirstOrDefault()
                        ?? "",
                    c.IsNpc,
                    false,
                    "",
                    ""
                ))
                .ToListAsync();
        await using (var shared = core.Read())
            choices.AddRange(
                (
                    await shared
                        .Animals.Select(a => new
                        {
                            a.Id,
                            a.Name,
                            a.AnimalType,
                            a.Behaviour,
                        })
                        .ToArrayAsync()
                ).Select(a => new SceneNpcChoice(
                    SceneActor.ForAnimal(a.Id),
                    a.Name,
                    "Animal",
                    "",
                    true,
                    true,
                    a.AnimalType,
                    a.Behaviour
                ))
            );
        return choices
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .ThenBy(c => c.IsAnimal)
            .ThenBy(c => Math.Abs(c.CharacterId))
            .ToArray();
    }

    public async Task<IReadOnlyList<SceneCombatant>> CombatantsAsync(int sceneId)
    {
        await using var db = campaign.Read();
        var tokens = await Combatants(db, sceneId).Include(t => t.Character).ToArrayAsync();
        return await BuildCombatants(
            db,
            // Travellers and animals first, then NPCs, each in the order they were added.
            tokens.OrderBy(t => t.Character?.IsNpc == true).ThenBy(t => t.Id).ToArray()
        );
    }

    /// <summary>Opening a scene only removes assignments that no longer hold: an inactive
    /// Traveller, or an animal since deleted from the bestiary. Adding Travellers is explicit.
    /// The file is only written to when there is something to remove.</summary>
    public async Task PruneInactiveTravellersAsync(int sceneId)
    {
        int[] stale;
        await using (var db = campaign.Read())
        {
            await RequireScene(db, sceneId);
            var tokens = await db
                .SceneTokens.Where(t => t.SceneId == sceneId)
                .Select(t => new
                {
                    t.Id,
                    t.AnimalId,
                    Inactive = t.Character != null && !t.Character.IsNpc && t.Character.Inactive,
                })
                .ToArrayAsync();
            var animals = await AnimalService.FindAsync(
                core,
                tokens.Where(t => t.AnimalId is not null).Select(t => t.AnimalId!.Value)
            );
            stale = tokens
                .Where(t =>
                    t.Inactive || (t.AnimalId is { } animalId && !animals.ContainsKey(animalId))
                )
                .Select(t => t.Id)
                .ToArray();
        }
        if (stale.Length == 0)
            return;
        await using var write = campaign.Write();
        await write.SceneTokens.Where(t => stale.Contains(t.Id)).ExecuteDeleteAsync();
    }

    public async Task<SceneCombatant> AddNpcInstanceAsync(int sceneId, int characterId)
    {
        const string missing = "Choose an NPC or Animal from this campaign.";
        int? animalId = SceneActor.IsAnimal(characterId) ? SceneActor.AnimalId(characterId) : null;
        string baseName;
        if (animalId is { } wanted)
            baseName =
                (await AnimalService.FindAsync(core, [wanted]))
                    .GetValueOrDefault(wanted)
                    ?.Character.Name
                ?? throw new ArgumentException(missing);
        else
        {
            await using var read = campaign.Read();
            baseName =
                await read
                    .Characters.Where(c => c.Id == characterId && c.IsNpc)
                    .Select(c => c.Name)
                    .SingleOrDefaultAsync()
                ?? throw new ArgumentException(missing);
        }
        await using var db = campaign.Write();
        await RequireScene(db, sceneId);
        var number =
            (await Instances(db, sceneId, characterId).MaxAsync(t => t.InstanceNumber) ?? 0) + 1;
        var token = new SceneTokenEntity
        {
            SceneId = sceneId,
            CharacterId = animalId is null ? characterId : null,
            AnimalId = animalId,
            InstanceNumber = number,
            Name = baseName,
        };
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.SceneTokens.Add(token);
        await db.SaveChangesAsync();
        await NormalizeInstanceNames(db, sceneId, characterId, baseName, addedId: token.Id);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return (await BuildCombatants(db, [token])).Single();
    }

    public async Task<SceneCombatant> PositionCombatantAsync(
        int sceneId,
        int id,
        int? column,
        int? row,
        EncounterSnapshot? encounter = null
    )
    {
        if (column.HasValue != row.HasValue || column < 0 || row < 0)
            throw new ArgumentException("Choose a grid square on the map.");
        return await EditCombatant(
            sceneId,
            id,
            t =>
            {
                t.Column = column;
                t.Row = row;
            },
            encounter
        );
    }

    public Task<SceneCombatant> SetCombatantVisibilityAsync(int sceneId, int id, bool visible) =>
        EditCombatant(sceneId, id, t => t.IsVisible = visible);

    public Task<SceneCombatant> RenameNpcInstanceAsync(int sceneId, int id, string name) =>
        EditCombatant(
            sceneId,
            id,
            t =>
            {
                if (t.AnimalId is null && t.Character?.IsNpc != true)
                    throw new ArgumentException(
                        "Only NPC and Animal instance names can be edited here."
                    );
                var trimmed = name.Trim();
                if (trimmed.Length is 0 or > 160)
                    throw new ArgumentException("Enter a name of up to 160 characters.");
                t.Name = trimmed;
                t.HasCustomName = true;
            }
        );

    public async Task RemoveNpcInstanceAsync(int sceneId, int id)
    {
        await using var db = campaign.Write();
        var token =
            await Combatants(db, sceneId)
                .Include(t => t.Character)
                .SingleOrDefaultAsync(t => t.Id == id && (t.AnimalId != null || t.Character!.IsNpc))
            ?? throw new ArgumentException("Choose an NPC or Animal instance from this scene.");
        var characterId = ActorId(token);
        // The remaining instances are renumbered from the name they were all given.
        var baseName = token.AnimalId is { } animalId
            ? (await AnimalService.FindAsync(core, [animalId]))
                .GetValueOrDefault(animalId)
                ?.Character.Name
            : token.Character!.Name;
        db.SceneTokens.Remove(token);
        var scene = await db.Scenes.SingleAsync(s => s.Id == sceneId);
        if (scene.EncounterState is not null)
            scene.EncounterState = System.Text.Json.JsonSerializer.Serialize(
                Encounter.ClearMapState(
                    System.Text.Json.JsonSerializer.Deserialize<EncounterSnapshot>(
                        scene.EncounterState
                    )!,
                    id
                )
            );
        if (baseName is not null)
            await NormalizeInstanceNames(db, sceneId, characterId, baseName, removedId: id);
        await db.SaveChangesAsync();
    }

    private async Task<SceneCombatant> EditCombatant(
        int sceneId,
        int id,
        Action<SceneTokenEntity> edit,
        EncounterSnapshot? encounter = null
    )
    {
        await using var db = campaign.Write();
        var token =
            await Combatants(db, sceneId)
                .Include(t => t.Character)
                .SingleOrDefaultAsync(t => t.Id == id)
            ?? throw new ArgumentException("This combatant is no longer in this scene.");
        var wasOnMap = token.Column.HasValue && token.Row.HasValue;
        edit(token);
        if (wasOnMap && !token.Column.HasValue)
        {
            var scene = await db.Scenes.SingleAsync(s => s.Id == sceneId);
            encounter ??= scene.EncounterState is null
                ? null
                : System.Text.Json.JsonSerializer.Deserialize<EncounterSnapshot>(
                    scene.EncounterState
                );
            if (encounter is not null)
                encounter = Encounter.ClearMapState(encounter, id);
        }
        if (encounter is not null)
        {
            var scene = await db.Scenes.SingleAsync(s => s.Id == sceneId);
            scene.EncounterState = System.Text.Json.JsonSerializer.Serialize(encounter);
        }
        await db.SaveChangesAsync();
        return (await BuildCombatants(db, [token])).SingleOrDefault()
            ?? throw new ArgumentException("This combatant is no longer in this scene.");
    }

    /// <summary>The CharacterId a token is known by in the scene: its character, or its animal as
    /// a negative number.</summary>
    private static int ActorId(SceneTokenEntity token) =>
        token.AnimalId is { } animalId ? SceneActor.ForAnimal(animalId) : token.CharacterId!.Value;

    /// <summary>Turns tokens into combatants, reading each one's character from the campaign file
    /// or its animal from the shared bestiary. A token whose animal has been deleted is left out.</summary>
    private async Task<SceneCombatant[]> BuildCombatants(
        CampaignDbContext db,
        IReadOnlyList<SceneTokenEntity> tokens
    )
    {
        var ids = tokens
            .Where(t => t.CharacterId is not null)
            .Select(t => t.CharacterId!.Value)
            .Distinct()
            .ToArray();
        var characters = await db
            .Characters.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.IsNpc,
                HasTokenImage = c.TokenImage != null,
                c.Upp,
                c.PlayerName,
                c.Speed,
                c.Race,
                c.VisualDistance,
            })
            .ToDictionaryAsync(c => c.Id);
        var occupations = await db
            .NPCs.AsNoTracking()
            .Where(n => ids.Contains(n.CharacterId))
            .ToDictionaryAsync(n => n.CharacterId, n => n.Occupation);
        var skills = (
            await db
                .CharacterSkills.AsNoTracking()
                .Where(s => ids.Contains(s.CharacterId))
                .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
                .ToArrayAsync()
        ).ToLookup(s => s.CharacterId);
        var tolerances = await InjuryToleranceStore.LoadAsync(
            db.CharacterInjuryTolerances.Where(t => ids.Contains(t.CharacterId))
        );
        var animals = await AnimalService.FindAsync(
            core,
            tokens.Where(t => t.AnimalId is not null).Select(t => t.AnimalId!.Value)
        );
        var entries = new List<SceneCombatant>();
        foreach (var token in tokens)
        {
            if (token.AnimalId is { } animalId)
            {
                if (!animals.TryGetValue(animalId, out var animal))
                    continue;
                var actorId = SceneActor.ForAnimal(animalId);
                var animalSkills = (animal.Character.Skills ?? [])
                    .Select(s => s with { CharacterId = actorId })
                    .ToList();
                // Every animal can fight with what it has, trained or not.
                if (
                    !animalSkills.Any(s =>
                        s.Name.Equals("Melee", StringComparison.OrdinalIgnoreCase)
                    )
                )
                    animalSkills.Add(new CharacterSkill(0, actorId, "Melee", 0));
                entries.Add(
                    new SceneCombatant(
                        token.Id,
                        actorId,
                        token.Name,
                        true,
                        animal.Character.TokenImage != null,
                        token.IsVisible,
                        token.Column,
                        token.Row,
                        "",
                        SkillRules.Rank(animalSkills, "Tactics (Military)"),
                        "",
                        "",
                        SkillRules.Rank(animalSkills, "Tactics"),
                        animalSkills,
                        animal.Character.Speed,
                        true,
                        animal.Character.Name,
                        animal.Hits,
                        animal.Traits,
                        animal.NaturalAttacks,
                        animal.Character.InjuryTolerances ?? [],
                        "Animal"
                    )
                );
                continue;
            }
            if (
                token.CharacterId is not { } characterId
                || !characters.TryGetValue(characterId, out var character)
            )
                continue;
            var owned = skills[characterId].ToArray();
            entries.Add(
                new SceneCombatant(
                    token.Id,
                    characterId,
                    character.IsNpc ? token.Name : character.Name,
                    character.IsNpc,
                    character.HasTokenImage,
                    token.IsVisible,
                    token.Column,
                    token.Row,
                    character.Upp,
                    SkillRules.Rank(owned, "Tactics (Military)"),
                    character.PlayerName,
                    occupations.GetValueOrDefault(characterId) ?? "",
                    SkillRules.Rank(owned, "Tactics"),
                    owned,
                    character.Speed,
                    false,
                    "",
                    0,
                    "",
                    [],
                    tolerances[characterId].ToArray(),
                    character.Race,
                    character.VisualDistance
                )
            );
        }
        return entries.ToArray();
    }

    /// <summary>The tokens that take part in a scene: animals, NPCs and active Travellers.</summary>
    private static IQueryable<SceneTokenEntity> Combatants(CampaignDbContext db, int sceneId) =>
        db.SceneTokens.Where(t =>
            t.SceneId == sceneId
            && (t.AnimalId != null || t.Character!.IsNpc || !t.Character.Inactive)
        );

    /// <summary>A scene's tokens for one character or one animal.</summary>
    private static IQueryable<SceneTokenEntity> Instances(
        CampaignDbContext db,
        int sceneId,
        int characterId
    )
    {
        if (!SceneActor.IsAnimal(characterId))
            return db.SceneTokens.Where(t => t.SceneId == sceneId && t.CharacterId == characterId);
        var animalId = SceneActor.AnimalId(characterId);
        return db.SceneTokens.Where(t => t.SceneId == sceneId && t.AnimalId == animalId);
    }

    private static async Task RequireScene(CampaignDbContext db, int sceneId)
    {
        if (!await db.Scenes.AnyAsync(s => s.Id == sceneId))
            throw new ArgumentException("Choose a scene from this campaign.");
    }

    public async Task<SceneSummary> SaveGridAsync(
        int sceneId,
        string colour,
        double width,
        int opacity,
        int? gridSize = null
    )
    {
        var scene =
            await FindAsync(sceneId)
            ?? throw new ArgumentException("Choose a scene from this campaign.");
        var size = gridSize ?? scene.GridSize;
        if (
            size < 1
            || !System.Text.RegularExpressions.Regex.IsMatch(colour, "^#[0-9a-fA-F]{6}$")
            || !double.IsFinite(width)
            || width <= 0
            || width > size
            || opacity is < 0 or > 100
        )
            throw new ArgumentException(
                "Grid size must be positive. Choose a colour, a positive line width no larger than a square, and opacity from 0 to 100%."
            );
        await using var db = campaign.Write();
        // Avoid loading/replacing the large image or changing its revision/camera key.
        var changed = await db
            .Scenes.Where(s => s.Id == sceneId)
            .ExecuteUpdateAsync(s =>
                s.SetProperty(s => s.FogState, s => s.GridSize == size ? s.FogState : null)
                    .SetProperty(
                        s => s.PolygonState,
                        s => s.GridSize == size ? s.PolygonState : null
                    )
                    .SetProperty(s => s.GridSize, size)
                    .SetProperty(s => s.GridColour, colour)
                    .SetProperty(s => s.GridlineWidth, width)
                    .SetProperty(s => s.GridOpacity, opacity)
            );
        if (changed == 0)
            throw new ArgumentException("This scene is no longer available.");
        return scene with
        {
            GridSize = size,
            GridColour = colour,
            GridlineWidth = width,
            GridOpacity = opacity,
        };
    }
}
