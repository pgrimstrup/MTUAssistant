using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core.Data;

namespace MTU.Core;

public sealed class SceneInput
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public string Name { get; set; } = "";
    public int GridSize { get; set; } = 100;
    public string GridColour { get; set; } = "#000000";
    public int GridOpacity { get; set; } = 50;
    public double GridlineWidth { get; set; } = 2;

    /// <summary>Ambient Light in metres. Null leaves the saved value as it is.</summary>
    public int? AmbientVisualDistance { get; set; }
}

public sealed record SceneSummary(
    int Id,
    int CampaignId,
    string Name,
    int GridSize,
    string GridColour,
    int GridOpacity,
    double GridlineWidth,
    long Revision,
    int ImageBytes,
    // True when an active Traveller is in the scene's roster, placed on the map or not.
    bool HasTravellers = false,
    // The scene's Ambient Light in metres.
    int AmbientVisualDistance = 0
);

public sealed record SceneImage(byte[] Bytes, string ContentType);

public sealed record SceneCharacter(int CharacterId, string Name, bool IsNpc, bool HasTokenImage);

/// <summary>Scenes, their tokens and encounters. Each call opens the campaign's own data file;
/// animal details come from the shared core data.</summary>
public sealed partial class SceneService(IServiceScopeFactory scopes, CampaignDatabases files)
{
    public const int MaxImageDimension = SceneImageInfo.MaxDimension;

    public async Task<IReadOnlyList<SceneCharacter>> CharactersAsync(int campaignId)
    {
        await using var db = files.Open(campaignId);
        return await db
            .Characters.AsNoTracking()
            .Where(c => c.CampaignId == campaignId)
            .OrderBy(c => c.IsNpc)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new SceneCharacter(c.Id, c.Name, c.IsNpc, c.TokenImage != null))
            .ToArrayAsync();
    }

    public async Task<SceneImage?> TokenImageAsync(int campaignId, int characterId)
    {
        if (files.Find(campaignId) is null)
            return null;
        await using var db = files.Open(campaignId);
        var bytes = await db
            .Characters.AsNoTracking()
            .Where(c => c.Id == characterId && c.CampaignId == campaignId)
            .Select(c => c.TokenImage)
            .SingleOrDefaultAsync();
        return TokenImage(bytes);
    }

    /// <summary>The token image of a shared animal.</summary>
    public async Task<SceneImage?> AnimalTokenImageAsync(int animalId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var core = scope.ServiceProvider.GetRequiredService<CoreDataDbContext>();
        return TokenImage(
            await core
                .Animals.AsNoTracking()
                .Where(a => a.Id == animalId)
                .Select(a => a.TokenImage)
                .SingleOrDefaultAsync()
        );
    }

    /// <summary>The image of a scene token: its character's or its animal's token image.</summary>
    public async Task<SceneImage?> SceneTokenImageAsync(int campaignId, int tokenId)
    {
        if (files.Find(campaignId) is null)
            return null;
        await using var db = files.Open(campaignId);
        var token = await db
            .SceneTokens.AsNoTracking()
            .Where(t => t.Id == tokenId && t.Scene.CampaignId == campaignId)
            .Select(t => new { t.CharacterId, t.AnimalId })
            .SingleOrDefaultAsync();
        return token switch
        {
            { AnimalId: { } animalId } => await AnimalTokenImageAsync(animalId),
            { CharacterId: { } characterId } => await TokenImageAsync(campaignId, characterId),
            _ => null,
        };
    }

    private static SceneImage? TokenImage(byte[]? bytes) =>
        bytes is not null && CharacterToken.ContentType(bytes) is { } type
            ? new SceneImage(bytes, type)
            : null;

    public async Task<IReadOnlyList<SceneSummary>> ListAsync(int campaignId)
    {
        if (files.Find(campaignId) is null)
            return [];
        await using var db = files.Open(campaignId);
        return await db
            .Scenes.AsNoTracking()
            .Where(s => s.CampaignId == campaignId)
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new SceneSummary(
                s.Id,
                s.CampaignId,
                s.Name,
                s.GridSize,
                s.GridColour,
                s.GridOpacity,
                s.GridlineWidth,
                s.Revision,
                s.Image.Length,
                db.SceneTokens.Any(t =>
                    t.SceneId == s.Id
                    && t.Character != null
                    && t.Character.CampaignId == campaignId
                    && !t.Character.IsNpc
                    && !t.Character.Inactive
                ),
                s.AmbientVisualDistance
            ))
            .ToArrayAsync();
    }

    public async Task<SceneSummary?> FindAsync(int campaignId, int id) =>
        (await ListAsync(campaignId)).SingleOrDefault(s => s.Id == id);

    public async Task<SceneImage?> ImageAsync(int campaignId, int id)
    {
        if (files.Find(campaignId) is null)
            return null;
        await using var db = files.Open(campaignId);
        return await db
            .Scenes.AsNoTracking()
            .Where(s => s.Id == id && s.CampaignId == campaignId)
            .Select(s => new SceneImage(s.Image, s.ContentType))
            .SingleOrDefaultAsync();
    }

    public async Task<SceneSummary> SaveAsync(SceneInput input, byte[]? image = null)
    {
        var name = input.Name.Trim();
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter a scene name of up to 120 characters.");
        if (
            input.GridSize < 1
            || input.GridOpacity is < 0 or > 100
            || !double.IsFinite(input.GridlineWidth)
            || input.GridlineWidth <= 0
            || input.GridlineWidth > input.GridSize
        )
            throw new ArgumentException(
                "Grid size must be positive, opacity 0–100%, and line width greater than zero and no larger than a square."
            );
        if (!System.Text.RegularExpressions.Regex.IsMatch(input.GridColour, "^#[0-9a-fA-F]{6}$"))
            throw new ArgumentException("Choose a valid grid colour.");
        if (input.AmbientVisualDistance is { } ambient)
            LineOfSight.Validate(ambient, "Ambient Light");
        string? contentType = null;
        if (image is not null)
        {
            contentType = SceneImageInfo.Read(image).ContentType;
        }
        if (input.Id == 0 && image is null)
            throw new ArgumentException("Choose a background image.");
        if (files.Find(input.CampaignId) is null)
            throw new ArgumentException("Select an existing campaign.");
        await using var db = files.Open(input.CampaignId);
        var entity =
            input.Id == 0
                ? new SceneEntity { CampaignId = input.CampaignId }
                : await db.Scenes.SingleOrDefaultAsync(s =>
                    s.Id == input.Id && s.CampaignId == input.CampaignId
                ) ?? throw new ArgumentException("This scene is not in the selected campaign.");
        if (input.Id == 0)
            db.Scenes.Add(entity);
        entity.Name = name;
        // Fog and polygons are positioned by the grid, so a new grid size or image discards them.
        if (entity.GridSize != input.GridSize || image is not null)
        {
            entity.FogState = null;
            entity.PolygonState = null;
        }
        entity.GridSize = input.GridSize;
        entity.GridColour = input.GridColour;
        entity.GridOpacity = input.GridOpacity;
        entity.GridlineWidth = input.GridlineWidth;
        if (input.AmbientVisualDistance is { } metres)
            entity.AmbientVisualDistance = metres;
        entity.Revision++;
        if (image is not null)
        {
            entity.Image = image;
            entity.ContentType = contentType!;
        }
        await db.SaveChangesAsync();
        return new(
            entity.Id,
            entity.CampaignId,
            entity.Name,
            entity.GridSize,
            entity.GridColour,
            entity.GridOpacity,
            entity.GridlineWidth,
            entity.Revision,
            entity.Image.Length,
            await db.SceneTokens.AnyAsync(t =>
                t.SceneId == entity.Id
                && t.Character != null
                && t.Character.CampaignId == entity.CampaignId
                && !t.Character.IsNpc
                && !t.Character.Inactive
            ),
            entity.AmbientVisualDistance
        );
    }

    public async Task DeleteAsync(int campaignId, int id)
    {
        await using var db = files.Open(campaignId);
        var scene =
            await db.Scenes.SingleOrDefaultAsync(s => s.Id == id && s.CampaignId == campaignId)
            ?? throw new ArgumentException("This scene is not in the selected campaign.");
        db.Scenes.Remove(scene);
        await db.SaveChangesAsync();
    }
}
