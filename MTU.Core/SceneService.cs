using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public sealed class SceneInput
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int GridSize { get; set; } = 100;
    public string GridColour { get; set; } = "#000000";
    public int GridOpacity { get; set; } = 50;
    public double GridlineWidth { get; set; } = 2;

    /// <summary>Ambient Light in metres. Null leaves the saved value as it is.</summary>
    public int? AmbientVisualDistance { get; set; }
}

/// <summary>A scene of the current campaign. CampaignKey names the campaign's data file, and with
/// the scene Id makes up the address of the scene's image.</summary>
public sealed record SceneSummary(
    int Id,
    string CampaignKey,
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

/// <summary>How a scene refers to its combatants. A combatant's CharacterId is positive for one of
/// the campaign's characters and negative for an animal of the shared bestiary, so the two can
/// never be confused although they are numbered separately, in different data files.</summary>
public static class SceneActor
{
    public static int ForAnimal(int animalId) => -animalId;

    public static bool IsAnimal(int characterId) => characterId < 0;

    /// <summary>The bestiary Id of an animal combatant.</summary>
    public static int AnimalId(int characterId) => -characterId;
}

/// <summary>The current campaign's Scenes and their combatants. Scenes and tokens are in the
/// campaign's data file; the animals some tokens stand for are in core-data.dat.</summary>
public sealed partial class SceneService(CampaignStore campaign, CoreDataStore core)
{
    public const int MaxImageDimension = SceneImageInfo.MaxDimension;

    /// <summary>A token image by campaign key, so the address of an image stays good whichever
    /// campaign is in use. Null for an unknown campaign, character or animal.</summary>
    public async Task<SceneImage?> TokenImageAsync(string campaignKey, int characterId)
    {
        byte[]? bytes;
        if (SceneActor.IsAnimal(characterId))
        {
            var animalId = SceneActor.AnimalId(characterId);
            await using var shared = core.Read();
            bytes = await shared
                .Animals.Where(a => a.Id == animalId)
                .Select(a => a.TokenImage)
                .SingleOrDefaultAsync();
        }
        else
        {
            if (!campaign.Exists(campaignKey))
                return null;
            await using var db = campaign.Read(campaignKey);
            bytes = await db
                .Characters.Where(c => c.Id == characterId)
                .Select(c => c.TokenImage)
                .SingleOrDefaultAsync();
        }
        return bytes is not null && CharacterToken.ContentType(bytes) is { } type
            ? new SceneImage(bytes, type)
            : null;
    }

    public async Task<IReadOnlyList<SceneSummary>> ListAsync()
    {
        var key = campaign.Key;
        await using var db = campaign.Read();
        return await db
            .Scenes.OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Select(s => new SceneSummary(
                s.Id,
                key,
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
                    && !t.Character.IsNpc
                    && !t.Character.Inactive
                ),
                s.AmbientVisualDistance
            ))
            .ToArrayAsync();
    }

    public async Task<SceneSummary?> FindAsync(int id) =>
        (await ListAsync()).SingleOrDefault(s => s.Id == id);

    /// <summary>A scene's image by campaign key. Null for an unknown campaign or scene.</summary>
    public async Task<SceneImage?> ImageAsync(string campaignKey, int id)
    {
        if (!campaign.Exists(campaignKey))
            return null;
        await using var db = campaign.Read(campaignKey);
        return await db
            .Scenes.Where(s => s.Id == id)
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
        var key = campaign.Key;
        await using var db = campaign.Write();
        var entity =
            input.Id == 0
                ? new SceneEntity()
                : await db.Scenes.SingleOrDefaultAsync(s => s.Id == input.Id)
                    ?? throw new ArgumentException("This scene is not in the selected campaign.");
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
            key,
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
                && !t.Character.IsNpc
                && !t.Character.Inactive
            ),
            entity.AmbientVisualDistance
        );
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = campaign.Write();
        var scene =
            await db.Scenes.SingleOrDefaultAsync(s => s.Id == id)
            ?? throw new ArgumentException("This scene is not in the selected campaign.");
        db.Scenes.Remove(scene);
        await db.SaveChangesAsync();
    }
}
