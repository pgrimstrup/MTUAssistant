using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

/// <summary>Stores the Augments of a campaign's Travellers and NPCs, in the campaign's own file.
/// Adding, changing or removing an Attribute Augment for STR, DEX or END also moves the health the
/// Combat Tracker has saved for the character, so its hit points follow the Augment.</summary>
public sealed class AugmentService(CampaignDatabases files)
{
    public async Task<IReadOnlyList<Augment>> ListAsync(int campaignId, int characterId)
    {
        if (files.Find(campaignId) is null)
            return [];
        await using var db = files.Open(campaignId);
        return await Query(
                db.CharacterAugments.Where(a =>
                    a.CharacterId == characterId && a.Character.CampaignId == campaignId
                )
            )
            .ToArrayAsync();
    }

    /// <summary>The Augments of the given characters, by character ID, in name order.</summary>
    internal static async Task<ILookup<int, Augment>> LoadAsync(
        CampaignDbContext db,
        IReadOnlyCollection<int> characterIds
    ) =>
        (
            await Query(db.CharacterAugments.Where(a => characterIds.Contains(a.CharacterId)))
                .ToArrayAsync()
        ).ToLookup(a => a.CharacterId);

    private static IQueryable<Augment> Query(IQueryable<CharacterAugmentEntity> augments) =>
        augments
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .ThenBy(a => a.Id)
            .Select(a => new Augment(
                a.Id,
                a.CharacterId,
                a.Name,
                a.Type,
                a.Target,
                a.Dm,
                a.Exceptions
            ));

    /// <summary>Adds the Augment (Id 0) or saves a change to it, and returns its ID.</summary>
    public async Task<int> SaveAsync(int campaignId, Augment augment)
    {
        augment = AugmentRules.Validate(augment);
        if (files.Find(campaignId) is null)
            throw new ArgumentException("This character is not in the current campaign.");
        await using var db = files.Open(campaignId);
        await using var transaction = await db.BeginWriteTransactionAsync();
        var upp =
            await db
                .Characters.Where(c => c.Id == augment.CharacterId && c.CampaignId == campaignId)
                .Select(c => c.Upp)
                .SingleOrDefaultAsync()
            ?? throw new ArgumentException("This character is not in the current campaign.");
        var before = await Query(
                db.CharacterAugments.Where(a => a.CharacterId == augment.CharacterId)
            )
            .ToArrayAsync();
        var entity =
            augment.Id == 0
                ? new CharacterAugmentEntity { CharacterId = augment.CharacterId }
                : await db.CharacterAugments.SingleOrDefaultAsync(a =>
                    a.Id == augment.Id && a.CharacterId == augment.CharacterId
                ) ?? throw new ArgumentException("This Augment is no longer recorded.");
        if (augment.Id == 0)
            db.CharacterAugments.Add(entity);
        entity.Name = augment.Name;
        entity.Type = augment.Type;
        entity.Target = augment.Target;
        entity.Dm = augment.Dm;
        entity.Exceptions = augment.Exceptions;
        await db.SaveChangesAsync();
        var after = before
            .Where(a => a.Id != entity.Id)
            .Append(augment with { Id = entity.Id })
            .ToArray();
        await ShiftHealthAsync(db, campaignId, augment.CharacterId, upp, before, after);
        await transaction.CommitAsync();
        return entity.Id;
    }

    public async Task DeleteAsync(int campaignId, int characterId, int augmentId)
    {
        if (files.Find(campaignId) is null)
            throw new ArgumentException("This character is not in the current campaign.");
        await using var db = files.Open(campaignId);
        await using var transaction = await db.BeginWriteTransactionAsync();
        var entity = await db
            .CharacterAugments.Include(a => a.Character)
            .SingleOrDefaultAsync(a =>
                a.Id == augmentId
                && a.CharacterId == characterId
                && a.Character.CampaignId == campaignId
            );
        // Already removed: nothing to do.
        if (entity is null)
            return;
        var before = await Query(db.CharacterAugments.Where(a => a.CharacterId == characterId))
            .ToArrayAsync();
        var upp = entity.Character.Upp;
        db.CharacterAugments.Remove(entity);
        await db.SaveChangesAsync();
        var after = before.Where(a => a.Id != augmentId).ToArray();
        await ShiftHealthAsync(db, campaignId, characterId, upp, before, after);
        await transaction.CommitAsync();
    }

    // The Combat Tracker saves each token's current STR, DEX and END in its scene's encounter
    // state. When the Augments change a character's full scores, every saved value moves by the
    // same amount, so damage already taken is kept and the hit points follow the Augment.
    private static async Task ShiftHealthAsync(
        CampaignDbContext db,
        int campaignId,
        int characterId,
        string upp,
        IReadOnlyList<Augment> before,
        IReadOnlyList<Augment> after
    )
    {
        var old = AugmentRules.MaximumHealth(upp, before);
        var maximum = AugmentRules.MaximumHealth(upp, after);
        var delta = new CombatHealth(
            maximum.Strength - old.Strength,
            maximum.Dexterity - old.Dexterity,
            maximum.Endurance - old.Endurance
        );
        if (delta is { Strength: 0, Dexterity: 0, Endurance: 0 })
            return;
        var tokens = await db
            .SceneTokens.Where(t =>
                t.CharacterId == characterId && t.Scene.CampaignId == campaignId
            )
            .Select(t => new { t.Id, t.SceneId })
            .ToArrayAsync();
        foreach (var scene in tokens.GroupBy(t => t.SceneId))
        {
            var json = await db
                .Scenes.Where(s => s.Id == scene.Key)
                .Select(s => s.EncounterState)
                .SingleAsync();
            if (json is null)
                continue;
            var state = JsonSerializer.Deserialize<EncounterSnapshot>(json);
            if (state?.Attributes is not { } attributes)
                continue;
            var changed = false;
            foreach (var token in scene)
                if (attributes.TryGetValue(token.Id, out var health))
                {
                    attributes[token.Id] = health.Shifted(delta, maximum);
                    changed = true;
                }
            if (!changed)
                continue;
            var updated = JsonSerializer.Serialize(state);
            await db
                .Scenes.Where(s => s.Id == scene.Key)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EncounterState, updated));
        }
    }
}
