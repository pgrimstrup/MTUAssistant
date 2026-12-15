using MTU.Core;

/// <summary>Day lengths and tidal locking.</summary>
public static class WorldRotationChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        static bool Near(double? value, double? expected) =>
            value is { } a
            && expected is { } b
            && Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));

        // The house rule rolls.
        Check(
            WorldRotation.RolledHours(27, 2) == 8 && WorldRotation.RolledHours(32, 12) == 18,
            "A gas giant's day is 2D + 6 hours"
        );
        Check(
            WorldRotation.RolledHours(0, 2) == 6 && WorldRotation.RolledHours(2, 12) == 16,
            "A Size 0 to 2 world's day is 2D + 4 hours"
        );
        Check(
            WorldRotation.RolledHours(3, 2) == 12
                && WorldRotation.RolledHours(8, 6) == 24
                && WorldRotation.RolledHours(19, 12) == 42,
            "A larger world's day is 2D x 3 + 6 hours"
        );
        Check(WorldRotation.RolledHours(null, 6) == 24, "A world of unknown Size rolls as larger");
        Check(
            WorldRotation.DayText(0) == "0"
                && WorldRotation.DayText(24) == "24.0 hours"
                && WorldRotation.DayText(153.3) == "6.4 days",
            "Day text: 0 when locked to the star, else as a period"
        );

        // A made-up system around a G2 V star, with every die a 3 (2D = 6).
        var (stars, _) = SystemDataLookup.ParseStars("G2 V");
        PlacedWorld World(WorldType type, int orbit, int size) =>
            new(type, orbit, StarOrbits.OrbitDistanceAu(orbit)) { Size = size };
        PlacedWorld Satellite(
            WorldType type,
            int orbit,
            int size,
            SatelliteBand band,
            double km,
            bool twin = false
        ) =>
            World(type, orbit, size) with
            {
                IsSatellite = true,
                Band = band,
                SatelliteDistanceKm = km,
                IsDoublePlanet = twin,
            };
        PlacedWorld[] worlds =
        [
            World(WorldType.Inferno, 0, 6),
            World(WorldType.Hospitable, 3, 8),
            Satellite(WorldType.InnerWorld, 3, 2, SatelliteBand.Close, 400_000),
            Satellite(WorldType.Worldlet, 3, 1, SatelliteBand.Far, 1_000_000),
            World(WorldType.BigWorld, 5, 8),
            Satellite(WorldType.BigWorld, 5, 8, SatelliteBand.Close, 100_000, twin: true),
            World(WorldType.LargeGasGiant, 7, 27),
            Satellite(WorldType.IceWorld, 7, 1, SatelliteBand.Far, 70_000),
            World(WorldType.AsteroidBelt, 9, 0),
            World(WorldType.BigWorld, 1, 5),
            Satellite(WorldType.InnerWorld, 1, 5, SatelliteBand.Close, 50_000, twin: true),
            World(WorldType.IceWorld, 10, 6),
            Satellite(WorldType.IceWorld, 10, 3, SatelliteBand.Far, 1_000_000, twin: false),
        ];
        var system = new StarOrbitData(
            true,
            [
                new StarGroup(
                    "A",
                    StarSlot.Primary,
                    null,
                    null,
                    [new PlacedStar(stars[0], StarSlot.Primary)]
                )
                {
                    Worlds = worlds,
                },
            ],
            []
        );
        var dice = 0;
        var days = WorldRotation
            .AddDays(
                OrbitalPeriods.AddPeriods(system),
                () =>
                {
                    dice++;
                    return 3;
                }
            )
            .Groups[0]
            .Worlds;

        Check(dice == 24, "Every world and satellite but the belt rolls 2D, locked or not");
        Check(
            days[0] is { Lock: TidalLock.Star, DayHours: 0 },
            "A world in orbit 0 is locked to its star, with a day of 0"
        );
        Check(
            days[9] is { Lock: TidalLock.Star, DayHours: 0 },
            "A world in orbit 1 is locked to its star, even with a close binary satellite"
        );
        Check(
            days[1] is { Lock: TidalLock.None, DayHours: 24 },
            "A Size 8 world in orbit 3 rolls its day: 6 x 3 + 6 = 24 hours"
        );
        Check(
            days[2].Lock == TidalLock.World && Near(days[2].DayHours, days[2].PeriodDays * 24),
            "A close satellite is locked to its world: its day is its orbit"
        );
        Check(
            days[3] is { Lock: TidalLock.None, DayHours: 10 },
            "A far satellite rolls its day by its Size: 6 + 4 = 10 hours"
        );
        Check(
            days[4].Lock == TidalLock.Satellite
                && days[5].Lock == TidalLock.World
                && Near(days[4].DayHours, days[5].PeriodDays * 24)
                && Near(days[5].DayHours, days[5].PeriodDays * 24),
            "A world and its close binary satellite are locked to each other: both days are their orbit"
        );
        Check(days[6] is { Lock: TidalLock.None, DayHours: 12 }, "A gas giant: 6 + 6 = 12 hours");
        Check(
            days[7].PeriodDays * 24 < 10
                && days[7].Lock == TidalLock.World
                && Near(days[7].DayHours, days[7].PeriodDays * 24),
            "A far satellite whose rolled day is longer than its orbit is locked to its world"
        );
        Check(days[8] is { Lock: TidalLock.None, DayHours: null }, "A belt has no day");
        Check(
            days[10].Lock == TidalLock.World && Near(days[10].DayHours, days[10].PeriodDays * 24),
            "The close binary satellite of a world locked to its star is still locked to its world"
        );
        Check(
            days[11] is { Lock: TidalLock.None, DayHours: 24 } && days[12].Lock == TidalLock.None,
            "A world whose first satellite is far isn't locked to it"
        );

        // A whole system: Regina, which the generator always gives the same days.
        var regina = new SelectedWorld(
            "Regina",
            "Spinward Marches",
            "1910",
            "A788899-C",
            "703",
            "9",
            "F7 V BD M3 V",
            "Ri Pa Ph An Cp (Amindii)2 Varg0 Asla0 Sa Ht",
            "ImDd",
            null,
            "Spin"
        );
        var reginaWorlds = WorldPlacement
            .Describe(regina)
            .Groups.SelectMany(group => group.Worlds)
            .ToList();
        Check(
            reginaWorlds.All(world =>
                world.Type == WorldType.AsteroidBelt
                    ? world.DayHours is null
                    : world.DayHours is not null
            ),
            "Regina: every world and satellite but a belt has a day"
        );
        Check(
            reginaWorlds
                .Where(world => world.IsSatellite && world.Band == SatelliteBand.Close)
                .All(world => world.Lock == TidalLock.World),
            "Regina: every close satellite is locked to its world"
        );
        Check(
            reginaWorlds
                .Where(world => !world.IsSatellite && world.Orbit <= 1)
                .All(world => world is { Lock: TidalLock.Star, DayHours: 0 }),
            "Regina: every world in orbit 0 or 1 is locked to its star"
        );
        Check(
            WorldPlacement
                .Describe(regina)
                .Groups.SelectMany(group => group.Worlds)
                .Select(world => world.DayHours)
                .SequenceEqual(reginaWorlds.Select(world => world.DayHours)),
            "Regina gets the same days every time"
        );

        Console.WriteLine(
            "Day length: the house rule rolls, day text, locks to the star, the world and a close binary satellite, far satellites and the orbit cap, belts, and a whole system passed."
        );
    }
}
