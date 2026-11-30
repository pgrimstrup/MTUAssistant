using MTU.Core;

public static class FogChecks
{
    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        // Two campaigns are two data files; "Home" is the one in use.
        using var data = new TestData("Away");
        var away = data.Campaign.Key;
        var home = data.AddCampaign("Home");
        var scenes = data.Scenes;
        var scene = await scenes.SaveAsync(
            new SceneInput { Name = "Fog", GridSize = 100 },
            SceneImageChecks.Png(250, 180)
        );
        Check((await scenes.LoadFogAsync(scene.Id)).Count == 0, "New scenes start covered");
        Check(!await scenes.FogEnabledAsync(scene.Id), "Fog is off by default");
        await scenes.SetFogEnabledAsync(scene.Id, true);
        Check(await scenes.FogEnabledAsync(scene.Id), "Fog setting persists");
        await scenes.SaveFogAsync(scene.Id, scene.Revision, 100, [new(0, 0), new(2, 1), new(0, 0)]);
        var restored = await new SceneService(data.Campaign, data.Core).LoadFogAsync(scene.Id);
        Check(
            restored.SequenceEqual(new FogCell[] { new(0, 0), new(2, 1) }),
            "Fog persists, deduplicates and includes partial edge cells"
        );
        async Task Reject(Func<Task> operation, string message)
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
        // With the other campaign in use, this campaign's scene is out of reach.
        await data.InCampaignAsync(
            away,
            async () =>
            {
                await Reject(
                    () => scenes.SaveFogAsync(scene.Id, scene.Revision, 100, []),
                    "Campaign isolation"
                );
                await Reject(
                    async () =>
                    {
                        await scenes.LoadFogAsync(scene.Id);
                    },
                    "Fog reads respect campaigns"
                );
                await Reject(
                    () => scenes.SetFogEnabledAsync(scene.Id, false),
                    "Fog setting respects campaigns"
                );
                await Reject(
                    async () =>
                    {
                        await scenes.FogEnabledAsync(scene.Id);
                    },
                    "Fog setting reads respect campaigns"
                );
            }
        );
        Check(data.Campaign.Key == home, "The first campaign is in use again");
        await Reject(
            () => scenes.SaveFogAsync(scene.Id, scene.Revision, 100, [new(3, 0)]),
            "Out of map cells rejected"
        );
        await Reject(
            () => scenes.SaveFogAsync(scene.Id, scene.Revision, 100, [new(-1, 0)]),
            "Negative cells rejected"
        );
        await Reject(
            () => scenes.SaveFogAsync(scene.Id, scene.Revision + 1, 100, []),
            "Stale image rejected"
        );
        await Reject(
            () => scenes.SaveFogAsync(scene.Id, scene.Revision, 50, []),
            "Stale grid rejected"
        );
        Check((await scenes.LoadFogAsync(scene.Id)).Count == 2, "Invalid saves preserve fog");
        Check(await scenes.FogEnabledAsync(scene.Id), "Rejected changes leave the fog setting on");
        await scenes.SetFogEnabledAsync(scene.Id, false);
        Check(!await scenes.FogEnabledAsync(scene.Id), "Fog can be turned off");
        Check(
            (await scenes.LoadFogAsync(scene.Id)).Count == 2,
            "Turning fog off keeps the painted fog"
        );
        await scenes.SetFogEnabledAsync(scene.Id, true);
        await scenes.SaveGridAsync(scene.Id, "#ffffff", 1, 20, 100);
        Check((await scenes.LoadFogAsync(scene.Id)).Count == 2, "Grid styling preserves fog");
        await scenes.SaveGridAsync(scene.Id, "#ffffff", 1, 20, 50);
        Check((await scenes.LoadFogAsync(scene.Id)).Count == 0, "Grid size changes reset fog");
        await scenes.SaveFogAsync(scene.Id, scene.Revision, 50, [new(0, 0)]);
        await scenes.SaveAsync(
            new SceneInput
            {
                Id = scene.Id,
                Name = "Fog",
                GridSize = 50,
            },
            SceneImageChecks.Png(300, 200)
        );
        Check(
            (await scenes.LoadFogAsync(scene.Id)).Count == 0,
            "Replacement backgrounds reset fog"
        );
        Check(await scenes.FogEnabledAsync(scene.Id), "Scene edits keep the fog setting");
        Console.WriteLine(
            "Fog covered defaults, on/off setting, persistence, bounds, campaign isolation, stale saves and grid/image resets passed."
        );
    }
}
