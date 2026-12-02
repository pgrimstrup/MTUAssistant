using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

public static class VisualDistanceChecks
{
    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        static async Task Reject(Func<Task> operation, string message)
        {
            var rejected = false;
            try
            {
                await operation();
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Check(rejected, message);
        }

        Check(
            LineOfSight.SightMetres(24, 0) == 24
                && LineOfSight.SightMetres(0, 12) == 12
                && LineOfSight.SightMetres(9, 30) == 30
                && LineOfSight.SightMetres(30, 9) == 30
                && LineOfSight.SightMetres(0, 0) == 0,
            "The higher of the two distances is used, and 0 for both clears nothing"
        );

        {
            await using var data = await TestData.CreateAsync("Home", "Away");
            var scenes = data.Get<SceneService>();
            var scene = await scenes.SaveAsync(
                new SceneInput
                {
                    CampaignId = 1,
                    Name = "Sight",
                    GridSize = 100,
                },
                SceneImageChecks.Png(250, 180)
            );

            // The scene's Ambient Light.
            Check(
                await scenes.AmbientVisualDistanceAsync(1, scene.Id) == 0,
                "A new scene has no Ambient Light"
            );
            await scenes.SetAmbientVisualDistanceAsync(1, scene.Id, 24);
            Check(
                await new SceneService(
                    data.Get<IServiceScopeFactory>(),
                    data.Files
                ).AmbientVisualDistanceAsync(1, scene.Id) == 24,
                "The Ambient Light is saved with the scene"
            );
            await Reject(
                () => scenes.SetAmbientVisualDistanceAsync(1, scene.Id, -1),
                "A negative Ambient Light is rejected"
            );
            await Reject(
                () =>
                    scenes.SetAmbientVisualDistanceAsync(
                        1,
                        scene.Id,
                        LineOfSight.MaxVisualDistance + 1
                    ),
                "An Ambient Light over the limit is rejected"
            );
            await Reject(
                () => scenes.SetAmbientVisualDistanceAsync(2, scene.Id, 6),
                "Setting the Ambient Light respects campaigns"
            );
            await Reject(
                async () =>
                {
                    await scenes.AmbientVisualDistanceAsync(2, scene.Id);
                },
                "Reading the Ambient Light respects campaigns"
            );
            Check(
                await scenes.AmbientVisualDistanceAsync(1, scene.Id) == 24,
                "Rejected changes leave the Ambient Light alone"
            );
            await scenes.SaveGridAsync(1, scene.Id, "#ffffff", 1, 20, 50);
            await scenes.SaveAsync(
                new SceneInput
                {
                    Id = scene.Id,
                    CampaignId = 1,
                    Name = "Sight",
                    GridSize = 50,
                },
                SceneImageChecks.Png(300, 200)
            );
            Check(
                await scenes.AmbientVisualDistanceAsync(1, scene.Id) == 24,
                "A new grid size or background keeps the Ambient Light"
            );
            // The Scenes edit dialog saves the Ambient Light with the other scene details.
            var edited = await scenes.SaveAsync(
                new SceneInput
                {
                    Id = scene.Id,
                    CampaignId = 1,
                    Name = "Sight",
                    GridSize = 50,
                    AmbientVisualDistance = 12,
                }
            );
            Check(
                edited.AmbientVisualDistance == 12
                    && await scenes.AmbientVisualDistanceAsync(1, scene.Id) == 12
                    && (await scenes.FindAsync(1, scene.Id))?.AmbientVisualDistance == 12,
                "Saving a scene's details saves and lists its Ambient Light"
            );
            await Reject(
                () =>
                    scenes.SaveAsync(
                        new SceneInput
                        {
                            Id = scene.Id,
                            CampaignId = 1,
                            Name = "Sight",
                            GridSize = 50,
                            AmbientVisualDistance = -1,
                        }
                    ),
                "Saving a scene rejects a negative Ambient Light"
            );
            Check(
                await scenes.AmbientVisualDistanceAsync(1, scene.Id) == 12,
                "A rejected scene save leaves the Ambient Light alone"
            );
            await scenes.SetAmbientVisualDistanceAsync(1, scene.Id, LineOfSight.MaxVisualDistance);
            await scenes.SetAmbientVisualDistanceAsync(1, scene.Id, 0);
            Check(
                await scenes.AmbientVisualDistanceAsync(1, scene.Id) == 0,
                "The Ambient Light can be set back to 0"
            );

            // A Traveller's own Visual Distance.
            var characters = data.Get<CharacterService>();
            var id = await characters.SaveAsync(
                new Character(0, 1, "Player", "Scout", "", "777777", 0)
            );
            async Task<Character> Scout() =>
                (await characters.ListAsync(1)).Single(c => c.Id == id);
            Check((await Scout()).VisualDistance == 0, "A new Traveller has no Visual Distance");
            await characters.SaveAsync(await Scout() with { VisualDistance = 12 });
            Check((await Scout()).VisualDistance == 12, "A Traveller's Visual Distance is saved");
            await Reject(
                async () => await characters.SaveAsync(await Scout() with { VisualDistance = -1 }),
                "A negative Visual Distance is rejected"
            );
            await Reject(
                async () =>
                    await characters.SaveAsync(
                        await Scout() with
                        {
                            VisualDistance = LineOfSight.MaxVisualDistance + 1,
                        }
                    ),
                "A Visual Distance over the limit is rejected"
            );
            await characters.SaveAsync(await Scout() with { Speed = 9 });
            Check(
                (await Scout()) is { VisualDistance: 12, Speed: 9 },
                "Other edits keep the Visual Distance"
            );
            await scenes.MoveTravellersHereAsync(1, scene.Id);
            Check(
                (await scenes.CombatantsAsync(1, scene.Id)).Single(c => c.CharacterId == id)
                    is { VisualDistance: 12, IsNpc: false },
                "The Battlemap's combatant carries the Traveller's Visual Distance"
            );
        }

        Console.WriteLine(
            "Visual distance: ambient and character distances, limits, campaign isolation, scene edits and the combatant value passed."
        );
    }
}
