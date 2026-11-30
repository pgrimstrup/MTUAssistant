using MTU.Core;

namespace MTUAssistant.Services;

public static class SceneEndpoints
{
    public static void MapSceneImages(this WebApplication app)
    {
        // Addressed by campaign key, so an image address stays good whichever campaign is in use.
        app.MapGet(
            "/api/scenes/{campaign}/{sceneId:int}/image",
            async (string campaign, int sceneId, SceneService scenes) =>
            {
                var image = await scenes.ImageAsync(campaign, sceneId);
                return image is null
                    ? Results.NotFound()
                    : Results.File(image.Bytes, image.ContentType);
            }
        );
        // A negative character id names an animal of the shared bestiary (see SceneActor).
        app.MapGet(
            "/api/characters/{campaign}/{characterId:int}/token",
            async (string campaign, int characterId, SceneService scenes) =>
            {
                var image = await scenes.TokenImageAsync(campaign, characterId);
                return image is null
                    ? Results.NotFound()
                    : Results.File(image.Bytes, image.ContentType);
            }
        );
    }
}
