using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public sealed partial class SceneService
{
    public async Task<EncounterSnapshot?> LoadEncounterAsync(int sceneId)
    {
        await using var db = campaign.Read();
        await RequireScene(db, sceneId);
        var json = await db
            .Scenes.AsNoTracking()
            .Where(s => s.Id == sceneId)
            .Select(s => s.EncounterState)
            .SingleAsync();
        return json is null ? null : JsonSerializer.Deserialize<EncounterSnapshot>(json);
    }

    public async Task SaveEncounterAsync(int sceneId, EncounterSnapshot state)
    {
        await using var db = campaign.Write();
        var json = JsonSerializer.Serialize(state);
        // Keep combat state independent of image revisions, grid changes and token movement.
        var changed = await db
            .Scenes.Where(s => s.Id == sceneId)
            .ExecuteUpdateAsync(s => s.SetProperty(s => s.EncounterState, json));
        if (changed == 0)
            throw new ArgumentException("Choose a scene from this campaign.");
    }
}
