using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core.Data;

namespace MTU.Core;

public sealed record SceneCombatant(
    int Id,
    int CharacterId,
    string Name,
    bool IsNpc,
    bool HasTokenImage,
    bool IsVisible,
    int? Column,
    int? Row,
    // A character's UPP with its Attribute Augments added, so every DM and the hit points use the
    // augmented scores.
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
    int VisualDistance = 0,
    // A Traveller's or NPC's Augments. Animals have none.
    IReadOnlyList<Augment>? Augments = null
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
    /// <summary>What an animal shows as its race in the Combat Tracker.</summary>
    public const string AnimalRace = "Animal";

    /// <summary>The NPCs and active Travellers of the campaign and every shared animal, by name.
    /// An animal's CharacterId is its animal ID: IsAnimal tells the two apart.</summary>
    public async Task<IReadOnlyList<SceneNpcChoice>> NpcChoicesAsync(int campaignId)
    {
        await using var db = files.Open(campaignId);
        var characters = await db
            .Characters.AsNoTracking()
            .Where(c => c.CampaignId == campaignId && (c.IsNpc || !c.Inactive))
            .Select(c => new SceneNpcChoice(
                c.Id,
                c.Name,
                c.Race,
                db.NPCs.Where(n => n.CharacterId == c.Id).Select(n => n.Occupation).FirstOrDefault()
                    ?? "",
                c.IsNpc,
                false,
                "",
                ""
            ))
            .ToArrayAsync();
        await using var scope = scopes.CreateAsyncScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDataDbContext>();
        var animals = await core
            .Animals.AsNoTracking()
            .Select(a => new SceneNpcChoice(
                a.Id,
                a.Name,
                AnimalRace,
                "",
                true,
                true,
                a.AnimalType,
                a.Behaviour
            ))
            .ToArrayAsync();
        return characters
            .Concat(animals)
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .ThenBy(c => c.IsAnimal)
            .ThenBy(c => c.CharacterId)
            .ToArray();
    }

    public async Task<IReadOnlyList<SceneCombatant>> CombatantsAsync(int campaignId, int sceneId)
    {
        await using var db = files.Open(campaignId);
        var tokens = await Combatants(db, campaignId, sceneId)
            .AsNoTracking()
            .Include(t => t.Character)
            .ToArrayAsync();
        var npcs = tokens.Where(t => t.Character?.IsNpc == true).Select(t => t.Id).ToHashSet();
        // Travellers and animals first, then NPCs, each in the order they were added.
        return (await BuildCombatants(db, tokens))
            .OrderBy(e => npcs.Contains(e.Id))
            .ThenBy(e => e.Id)
            .ToArray();
    }

    // Opening a scene only removes invalid assignments; adding Travellers is explicit.
    public async Task PruneInactiveTravellersAsync(int campaignId, int sceneId)
    {
        await using var db = files.Open(campaignId);
        await RequireScene(db, campaignId, sceneId);
        var existing = await db
            .SceneTokens.Where(t =>
                t.SceneId == sceneId && t.Character != null && !t.Character.IsNpc
            )
            .Include(t => t.Character)
            .ToListAsync();
        db.SceneTokens.RemoveRange(
            existing.Where(t => t.Character!.Inactive || t.Character.CampaignId != campaignId)
        );
        await db.SaveChangesAsync();
    }

    /// <summary>Adds another instance of one of the campaign's NPCs to the scene.</summary>
    public async Task<SceneCombatant> AddNpcInstanceAsync(
        int campaignId,
        int sceneId,
        int characterId
    )
    {
        await using var db = files.Open(campaignId);
        await RequireScene(db, campaignId, sceneId);
        var character =
            await db
                .Characters.AsNoTracking()
                .SingleOrDefaultAsync(c =>
                    c.Id == characterId && c.CampaignId == campaignId && c.IsNpc
                )
            ?? throw new ArgumentException("Choose an NPC or Animal from this campaign.");
        return await AddInstanceAsync(db, sceneId, characterId, null, character.Name);
    }

    /// <summary>Adds another instance of a shared animal to the scene.</summary>
    public async Task<SceneCombatant> AddAnimalInstanceAsync(
        int campaignId,
        int sceneId,
        int animalId
    )
    {
        await using var db = files.Open(campaignId);
        await RequireScene(db, campaignId, sceneId);
        var name =
            await AnimalNameAsync(animalId)
            ?? throw new ArgumentException("Choose an NPC or Animal from this campaign.");
        return await AddInstanceAsync(db, sceneId, null, animalId, name);
    }

    private async Task<SceneCombatant> AddInstanceAsync(
        CampaignDbContext db,
        int sceneId,
        int? characterId,
        int? animalId,
        string name
    )
    {
        var number =
            (
                await db
                    .SceneTokens.Where(t =>
                        t.SceneId == sceneId
                        && (
                            characterId != null
                                ? t.CharacterId == characterId
                                : t.AnimalId == animalId
                        )
                    )
                    .MaxAsync(t => t.InstanceNumber)
                ?? 0
            ) + 1;
        var token = new SceneTokenEntity
        {
            SceneId = sceneId,
            CharacterId = characterId,
            AnimalId = animalId,
            InstanceNumber = number,
            Name = name,
        };
        await using var transaction = await db.BeginWriteTransactionAsync();
        db.SceneTokens.Add(token);
        await db.SaveChangesAsync();
        await NormalizeInstanceNames(db, sceneId, characterId, animalId, name, addedId: token.Id);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        var saved = await db
            .SceneTokens.AsNoTracking()
            .Include(t => t.Character)
            .SingleAsync(t => t.Id == token.Id);
        return (await BuildCombatants(db, [saved])).Single();
    }

    public async Task<SceneCombatant> PositionCombatantAsync(
        int campaignId,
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
            campaignId,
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

    public Task<SceneCombatant> SetCombatantVisibilityAsync(
        int campaignId,
        int sceneId,
        int id,
        bool visible
    ) => EditCombatant(campaignId, sceneId, id, t => t.IsVisible = visible);

    public Task<SceneCombatant> RenameNpcInstanceAsync(
        int campaignId,
        int sceneId,
        int id,
        string name
    ) =>
        EditCombatant(
            campaignId,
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

    public async Task RemoveNpcInstanceAsync(int campaignId, int sceneId, int id)
    {
        await using var db = files.Open(campaignId);
        var token =
            await Combatants(db, campaignId, sceneId)
                .Include(t => t.Character)
                .SingleOrDefaultAsync(t => t.Id == id && (t.AnimalId != null || t.Character!.IsNpc))
            ?? throw new ArgumentException("Choose an NPC or Animal instance from this scene.");
        db.SceneTokens.Remove(token);
        var scene = await db.Scenes.SingleAsync(s => s.Id == sceneId && s.CampaignId == campaignId);
        if (scene.EncounterState is not null)
            scene.EncounterState = System.Text.Json.JsonSerializer.Serialize(
                Encounter.ClearMapState(
                    System.Text.Json.JsonSerializer.Deserialize<EncounterSnapshot>(
                        scene.EncounterState
                    )!,
                    id
                )
            );
        var baseName =
            token.Character?.Name ?? await AnimalNameAsync(token.AnimalId!.Value) ?? token.Name;
        await NormalizeInstanceNames(
            db,
            sceneId,
            token.CharacterId,
            token.AnimalId,
            baseName,
            removedId: id
        );
        await db.SaveChangesAsync();
    }

    private async Task<string?> AnimalNameAsync(int animalId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDataDbContext>();
        return await core
            .Animals.Where(a => a.Id == animalId)
            .Select(a => a.Name)
            .SingleOrDefaultAsync();
    }

    private async Task<SceneCombatant> EditCombatant(
        int campaignId,
        int sceneId,
        int id,
        Action<SceneTokenEntity> edit,
        EncounterSnapshot? encounter = null
    )
    {
        await using var db = files.Open(campaignId);
        var token =
            await Combatants(db, campaignId, sceneId)
                .Include(t => t.Character)
                .SingleOrDefaultAsync(t => t.Id == id)
            ?? throw new ArgumentException("This combatant is no longer in this scene.");
        var wasOnMap = token.Column.HasValue && token.Row.HasValue;
        edit(token);
        if (wasOnMap && !token.Column.HasValue)
        {
            var scene = await db.Scenes.SingleAsync(s =>
                s.Id == sceneId && s.CampaignId == campaignId
            );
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
            var scene = await db.Scenes.SingleAsync(s =>
                s.Id == sceneId && s.CampaignId == campaignId
            );
            scene.EncounterState = System.Text.Json.JsonSerializer.Serialize(encounter);
        }
        await db.SaveChangesAsync();
        return (await BuildCombatants(db, [token])).SingleOrDefault()
            ?? throw new ArgumentException("This combatant is no longer in this scene.");
    }

    /// <summary>Turns scene tokens (with their Character loaded) into Combat Tracker entries,
    /// reading skills, Injury Tolerance and natural attacks from the campaign file or, for an
    /// animal, from the core data. Tokens of animals that no longer exist are left out.</summary>
    private async Task<SceneCombatant[]> BuildCombatants(
        CampaignDbContext db,
        IReadOnlyList<SceneTokenEntity> tokens
    )
    {
        var characterIds = tokens
            .Where(t => t.CharacterId != null)
            .Select(t => t.CharacterId!.Value)
            .Distinct()
            .ToArray();
        var animalIds = tokens
            .Where(t => t.AnimalId != null)
            .Select(t => t.AnimalId!.Value)
            .Distinct()
            .ToArray();
        var characterSkills = (
            await db
                .CharacterSkills.AsNoTracking()
                .Where(s => characterIds.Contains(s.CharacterId))
                .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
                .ToArrayAsync()
        ).ToLookup(s => s.CharacterId);
        var occupations = await db
            .NPCs.AsNoTracking()
            .Where(n => characterIds.Contains(n.CharacterId))
            .ToDictionaryAsync(n => n.CharacterId, n => n.Occupation);
        var characterTolerances = await InjuryToleranceStore.LoadAsync(
            db.CharacterInjuryTolerances.Where(t => characterIds.Contains(t.CharacterId))
        );
        var characterAugments = await AugmentService.LoadAsync(db, characterIds);
        var animals = await AnimalService.LoadAsync(scopes, animalIds);
        var result = new List<SceneCombatant>();
        foreach (var token in tokens)
        {
            if (token.AnimalId is { } animalId)
            {
                if (animals.GetValueOrDefault(animalId) is not { } animal)
                    continue;
                IReadOnlyList<CharacterSkill> skills = animal.Skills ?? [];
                // An animal always fights with Melee, at 0 when it has no rank.
                if (!skills.Any(s => s.Name.Equals("Melee", StringComparison.OrdinalIgnoreCase)))
                    skills = skills.Append(new CharacterSkill(0, animalId, "Melee", 0)).ToArray();
                result.Add(
                    new SceneCombatant(
                        token.Id,
                        animalId,
                        token.Name,
                        true,
                        animal.TokenImage != null,
                        token.IsVisible,
                        token.Column,
                        token.Row,
                        "",
                        SkillRules.Rank(skills, "Tactics (Military)"),
                        "",
                        "",
                        SkillRules.Rank(skills, "Tactics"),
                        skills,
                        animal.Speed,
                        true,
                        animal.Name,
                        animal.Hits,
                        animal.Traits,
                        animal.NaturalAttacks,
                        animal.InjuryTolerances ?? [],
                        AnimalRace
                    )
                );
                continue;
            }
            var character = token.Character!;
            var own = characterSkills[character.Id].ToArray();
            var augments = characterAugments[character.Id].ToArray();
            result.Add(
                new SceneCombatant(
                    token.Id,
                    character.Id,
                    character.IsNpc ? token.Name : character.Name,
                    character.IsNpc,
                    character.TokenImage != null,
                    token.IsVisible,
                    token.Column,
                    token.Row,
                    AugmentRules.EffectiveUpp(character.Upp, augments),
                    SkillRules.Rank(own, "Tactics (Military)"),
                    character.PlayerName,
                    occupations.GetValueOrDefault(character.Id) ?? "",
                    SkillRules.Rank(own, "Tactics"),
                    own,
                    character.Speed,
                    NaturalAttacks: [],
                    InjuryTolerances: characterTolerances[character.Id].ToArray(),
                    Race: character.Race,
                    VisualDistance: character.VisualDistance,
                    Augments: augments
                )
            );
        }
        return result.ToArray();
    }

    /// <summary>The scene's tokens that belong in its Combat Tracker: every animal and NPC, and
    /// the active Travellers of the campaign.</summary>
    private static IQueryable<SceneTokenEntity> Combatants(
        CampaignDbContext db,
        int campaignId,
        int sceneId
    ) =>
        db.SceneTokens.Where(t =>
            t.SceneId == sceneId
            && t.Scene.CampaignId == campaignId
            && (
                t.AnimalId != null
                || (
                    t.Character!.CampaignId == campaignId
                    && (t.Character.IsNpc || !t.Character.Inactive)
                )
            )
        );

    private static async Task RequireScene(CampaignDbContext db, int campaignId, int sceneId)
    {
        if (!await db.Scenes.AnyAsync(s => s.Id == sceneId && s.CampaignId == campaignId))
            throw new ArgumentException("Choose a scene from this campaign.");
    }

    public async Task<SceneSummary> SaveGridAsync(
        int campaignId,
        int sceneId,
        string colour,
        double width,
        int opacity,
        int? gridSize = null
    )
    {
        await using var db = files.Open(campaignId);
        var scene =
            await FindAsync(campaignId, sceneId)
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
        // Avoid loading/replacing the large image or changing its revision/camera key.
        using var writing = db.Write();
        var changed = await db
            .Scenes.Where(s => s.Id == sceneId && s.CampaignId == campaignId)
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
