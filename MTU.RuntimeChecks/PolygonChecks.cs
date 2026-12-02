using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

public static class PolygonChecks
{
    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        static ScenePolygon Polygon(params (int X, int Y)[] points) =>
            new([.. points.Select(p => new PolygonPoint(p.X, p.Y))]);
        static bool Same(IReadOnlyList<ScenePolygon> actual, params ScenePolygon[] expected) =>
            actual.Count == expected.Length
            && actual
                .Zip(expected)
                .All(pair =>
                    pair.First.Points.SequenceEqual(pair.Second.Points)
                    && pair.First.Active == pair.Second.Active
                );

        {
            await using var data = await TestData.CreateAsync("Home", "Away");
            var db = data.Campaign(1);
            var scenes = data.Get<SceneService>();
            // 250 x 180 pixels at 100 per square: half squares run 0-5 across and 0-3 down.
            var scene = await scenes.SaveAsync(
                new SceneInput
                {
                    CampaignId = 1,
                    Name = "Polygons",
                    GridSize = 100,
                },
                SceneImageChecks.Png(250, 180)
            );
            Check(
                (await scenes.LoadPolygonsAsync(1, scene.Id)).Count == 0,
                "New scenes have no polygons"
            );
            var triangle = Polygon((0, 0), (4, 0), (2, 2));
            var centres = Polygon((1, 1), (3, 1), (5, 3), (1, 3));
            Task Save(params ScenePolygon[] polygons) =>
                scenes.SavePolygonsAsync(1, scene.Id, scene.Revision, 100, polygons);
            await Save(triangle, centres);
            var restored = await new SceneService(
                data.Get<IServiceScopeFactory>(),
                data.Files
            ).LoadPolygonsAsync(1, scene.Id);
            Check(
                Same(restored, triangle, centres),
                "Polygons persist in order, on corners, centres and the image edge"
            );
            Check(restored.All(p => p.Active), "New polygons are active");
            var open = triangle with { Active = false };
            await Save(open, centres);
            Check(
                Same(await scenes.LoadPolygonsAsync(1, scene.Id), open, centres),
                "An inactive polygon stays inactive when saved"
            );
            await Save(triangle, centres);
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
            await Reject(
                () => scenes.SavePolygonsAsync(2, scene.Id, scene.Revision, 100, []),
                "Polygon saves respect campaigns"
            );
            await Reject(
                async () =>
                {
                    await scenes.LoadPolygonsAsync(2, scene.Id);
                },
                "Polygon reads respect campaigns"
            );
            await Reject(() => Save(Polygon((0, 0), (2, 0))), "Two points are not a polygon");
            await Reject(
                () => Save(Polygon((0, 0), (1, 0), (2, 2))),
                "Points between a corner and a centre are rejected"
            );
            await Reject(
                () => Save(Polygon((0, 0), (6, 0), (2, 2))),
                "Points right of the image are rejected"
            );
            await Reject(
                () => Save(Polygon((0, 0), (4, 0), (2, 4))),
                "Points below the image are rejected"
            );
            await Reject(
                () => Save(Polygon((0, 0), (4, 0), (-2, 2))),
                "Negative points are rejected"
            );
            await Reject(
                () => Save(Polygon((0, 0), (4, 0), (4, 0), (2, 2))),
                "Repeated points are rejected"
            );
            await Reject(
                () => Save(Polygon((0, 0), (4, 0), (2, 2), (0, 0))),
                "A polygon does not repeat its first point to close"
            );
            await Reject(
                () =>
                    Save(
                        Polygon([
                            .. Enumerable
                                .Range(0, SceneService.MaxPolygonPoints + 1)
                                .Select(i => (i % 2 * 2, i % 4 / 2 * 2)),
                        ])
                    ),
                "Polygons with too many points are rejected"
            );
            await Reject(
                () => Save([.. Enumerable.Repeat(triangle, SceneService.MaxPolygons + 1)]),
                "Too many polygons are rejected"
            );
            await Reject(
                () => Save(new ScenePolygon(null!)),
                "Polygons without points are rejected"
            );
            await Reject(
                () => scenes.SavePolygonsAsync(1, scene.Id, scene.Revision + 1, 100, [triangle]),
                "Stale image rejected"
            );
            await Reject(
                () => scenes.SavePolygonsAsync(1, scene.Id, scene.Revision, 50, [triangle]),
                "Stale grid rejected"
            );
            Check(
                Same(await scenes.LoadPolygonsAsync(1, scene.Id), triangle, centres),
                "Invalid saves preserve polygons"
            );
            await Save();
            Check(
                (await scenes.LoadPolygonsAsync(1, scene.Id)).Count == 0
                    && await db
                        .Scenes.AsNoTracking()
                        .Where(s => s.Id == scene.Id)
                        .Select(s => s.PolygonState)
                        .SingleAsync()
                        is null,
                "Deleting the last polygon clears the stored state"
            );
            await Save(triangle);
            await scenes.SaveFogAsync(1, scene.Id, scene.Revision, 100, [new(0, 0)]);
            Check(
                Same(await scenes.LoadPolygonsAsync(1, scene.Id), triangle)
                    && (await scenes.LoadFogAsync(1, scene.Id)).Count == 1,
                "Fog and polygons are saved independently"
            );
            await scenes.SaveGridAsync(1, scene.Id, "#ffffff", 1, 20, 100);
            Check(
                Same(await scenes.LoadPolygonsAsync(1, scene.Id), triangle),
                "Grid styling preserves polygons"
            );
            await scenes.SaveGridAsync(1, scene.Id, "#ffffff", 1, 20, 50);
            Check(
                (await scenes.LoadPolygonsAsync(1, scene.Id)).Count == 0,
                "Grid size changes reset polygons"
            );
            // At 50 per square the same image is 10 half squares across and 7 down.
            var wide = Polygon((0, 0), (10, 0), (9, 7), (1, 7));
            await scenes.SavePolygonsAsync(1, scene.Id, scene.Revision, 50, [wide]);
            var renamed = await scenes.SaveAsync(
                new SceneInput
                {
                    Id = scene.Id,
                    CampaignId = 1,
                    Name = "Renamed",
                    GridSize = 50,
                }
            );
            Check(
                Same(await scenes.LoadPolygonsAsync(1, scene.Id), wide),
                "Scene edits that keep the image and grid size keep polygons"
            );
            await Reject(
                () => scenes.SavePolygonsAsync(1, scene.Id, scene.Revision, 50, [wide]),
                "Saves from before a scene edit are rejected"
            );
            await scenes.SavePolygonsAsync(1, scene.Id, renamed.Revision, 50, [wide, wide]);
            await scenes.SaveAsync(
                new SceneInput
                {
                    Id = scene.Id,
                    CampaignId = 1,
                    Name = "Renamed",
                    GridSize = 50,
                },
                SceneImageChecks.Png(300, 200)
            );
            Check(
                (await scenes.LoadPolygonsAsync(1, scene.Id)).Count == 0,
                "Replacement backgrounds reset polygons"
            );
        }

        // Polygons stored before the active flag existed are read back as active.
        {
            await using var data = await TestData.CreateAsync("Legacy");
            var scenes = data.Get<SceneService>();
            var scene = await scenes.SaveAsync(
                new SceneInput { CampaignId = 1, Name = "Old scene" },
                SceneImageChecks.Png(250, 180)
            );
            Check(
                (await scenes.LoadPolygonsAsync(1, scene.Id)).Count == 0,
                "Existing scenes start with no polygons"
            );
            // The JSON is passed as a parameter because raw SQL treats braces as placeholders.
            var polygonDb = data.Campaign(1);
            using (polygonDb.Write())
                await polygonDb.Database.ExecuteSqlRawAsync(
                    "UPDATE Scenes SET PolygonState = {0} WHERE Id = {1};",
                    """[{"Points":[{"X":0,"Y":0},{"X":2,"Y":0},{"X":1,"Y":1}]}]""",
                    scene.Id
                );
            Check(
                Same(await scenes.LoadPolygonsAsync(1, scene.Id), Polygon((0, 0), (2, 0), (1, 1))),
                "Stored polygons are read back, and are active when no flag was stored"
            );
        }
        Console.WriteLine(
            "Polygon persistence, the active flag, snap-point and bounds validation, limits, campaign isolation, stale saves and grid/image resets passed."
        );
    }
}
