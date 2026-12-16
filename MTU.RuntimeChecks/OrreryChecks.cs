using MTU.Core;

/// <summary>The Orrery's model: the epoch, the seeded start angles and the bodies.</summary>
public static class OrreryChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        // The epoch is day 1 of year 0, and the Imperial year 365 days.
        Check(Orrery.ElapsedDays(0, 1) == 0, "The epoch is day 0");
        Check(Orrery.ElapsedDays(1105, 1) == 1105L * 365, "Day 1 of 1105");
        Check(Orrery.ElapsedDays(-1, 365) == -1, "The day before the epoch");
        Check(
            Orrery.ElapsedDays(1105, 200)
                == CampaignDates.AbsoluteDay(1105, 200) - CampaignDates.AbsoluteDay(0, 1),
            "Elapsed days agree with the campaign calendar"
        );

        static SelectedWorld World(
            string name,
            string hex,
            string uwp,
            string pbg,
            string worlds,
            string stellar,
            string remarks
        ) =>
            new(
                name,
                "Spinward Marches",
                hex,
                uwp,
                pbg,
                worlds,
                stellar,
                remarks,
                "ImDd",
                null,
                "Spin"
            );
        var regina = World(
            "Regina",
            "1910",
            "A788899-C",
            "703",
            "9",
            "F7 V BD M3 V",
            "Ri Pa Ph An Cp (Amindii)2 Varg0 Asla0 Sa Ht"
        );
        var system = WorldPlacement.Describe(regina);
        var model = Orrery.Describe(regina);
        var placedWorlds = system.Groups.SelectMany(group => group.Worlds).ToList();

        Check(model.Known, "Regina is known");
        Check(
            model
                .Groups.Select(group => group.Name)
                .SequenceEqual(system.Groups.Select(group => group.Name))
                && model
                    .Worlds.Select(world => world.Name)
                    .SequenceEqual(placedWorlds.Select(world => world.Name)),
            "The model has every group and world, in order"
        );
        var ids = model
            .Groups.Select(group => group.Id)
            .Concat(model.Groups.SelectMany(group => group.Stars).Select(star => star.Id))
            .Concat(model.Worlds.Select(world => world.Id))
            .ToList();
        Check(ids.Distinct().Count() == ids.Count, "Every body has its own id");
        string? lastWorld = null;
        foreach (var world in model.Worlds)
        {
            if (!world.IsSatellite)
            {
                lastWorld = world.Id;
                Check(world.ParentId.StartsWith("g:"), $"{world.Name} orbits a star group");
            }
            else
                Check(world.ParentId == lastWorld, $"{world.Name} orbits the world before it");
        }
        Check(
            model.Groups.All(group => group.StartDegrees is >= 0 and < 360)
                && model.Worlds.All(world =>
                    world.StartDegrees is >= 0 and < 360
                    && world.RotationStartDegrees is >= 0 and < 360
                ),
            "Start angles are from 0 up to 360 degrees"
        );
        Check(
            model.Worlds.Select(world => world.StartDegrees).Distinct().Count()
                > model.Worlds.Count / 2,
            "Start angles differ from body to body"
        );
        Check(
            model
                .Worlds.Zip(placedWorlds)
                .All(pair =>
                    pair.First.PeriodDays == pair.Second.PeriodDays
                    && pair.First.DayHours == pair.Second.DayHours
                    && pair.First.Lock == pair.Second.Lock.ToString()
                    && pair.First.Distance
                        == (
                            pair.Second.IsSatellite
                                ? pair.Second.SatelliteDistanceKm
                                : pair.Second.DistanceAu
                        )
                ),
            "The model carries each world's distance, period, day and lock unchanged"
        );
        Check(
            model.Worlds.Zip(placedWorlds).All(pair => pair.First.Uwp == pair.Second.Uwp)
                && model.Worlds.Single(world => world.Style == "main").Uwp == "A788899-C"
                && model
                    .Worlds.Where(world => world.Style == "giant")
                    .All(world => world.Uwp is null)
                && model.Worlds.Any(world => world.Style == "other" && world.Uwp is { Length: 9 }),
            "The model carries each world's UWP: the main world's from the data, the others' generated, none for a gas giant"
        );
        Check(
            model.Worlds.Zip(placedWorlds).All(pair => pair.First.Rings == pair.Second.Rings)
                && model.Worlds.All(world => world.Rings >= 0)
                && model
                    .Worlds.Where(world => world.Style == "belt")
                    .All(world => world.Rings == 0),
            "The model carries each world's rings, none for a belt"
        );
        Check(
            model.Worlds.All(world => !world.IsBeltMainWorld),
            "A main world that isn't a belt is drawn as itself"
        );
        // Capella (Solomani Rim 1440): its main world is a belt (As).
        var capella = World(
            "Capella",
            "1440",
            "B000597-B",
            "323",
            "9",
            "G1 III G8 III M1 V M5 V",
            "As Ni Va"
        );
        var capellaWorlds = WorldPlacement
            .Describe(capella)
            .Groups.SelectMany(group => group.Worlds)
            .ToList();
        var capellaMainName = capellaWorlds.Single(world => world.IsMainWorld).Name;
        var capellaModel = Orrery.Describe(capella);
        var capellaBelt = capellaModel.Worlds.Single(world =>
            world.Id == "w:" + capellaMainName + Orrery.BeltSuffix
        );
        var capellaMain = capellaModel.Worlds.Single(world => world.Style == "main");
        Check(
            capellaWorlds.Single(world => world.IsMainWorld).Type == WorldType.AsteroidBelt
                && capellaBelt is { Style: "belt", Kind: "AsteroidBelt", IsBeltMainWorld: true }
                && capellaMain is { Kind: "Worldlet", IsBeltMainWorld: true, Uwp: "B000597-B" }
                && capellaMain.Id == "w:" + capellaMainName
                && capellaBelt.Name == capellaMainName,
            "A belt main world is drawn as its belt, with a worldlet in it as the main world"
        );
        Check(
            capellaMain.Orbit == capellaBelt.Orbit
                && capellaMain.Distance == capellaBelt.Distance
                && capellaMain.PeriodDays == capellaBelt.PeriodDays
                && capellaMain.StartDegrees == capellaBelt.StartDegrees
                && capellaMain.ParentId == capellaBelt.ParentId,
            "The worldlet is in its belt's orbit"
        );
        Check(
            capellaModel.Worlds.Count == capellaWorlds.Count + 1
                && capellaModel
                    .Worlds.Where(world => world != capellaBelt)
                    .Select(world => world.Name)
                    .SequenceEqual(capellaWorlds.Select(world => world.Name))
                && capellaModel.Worlds.Count(world => world.IsBeltMainWorld) == 2,
            "Only the belt is added; every other world is drawn as it was"
        );
        Check(
            Orrery
                .Describe(regina)
                .Worlds.Select(world => world.StartDegrees)
                .SequenceEqual(model.Worlds.Select(world => world.StartDegrees)),
            "Regina gets the same start angles every time"
        );
        var other = Orrery.Describe(regina with { Hex = "1911" });
        Check(
            !other
                .Groups.Select(group => group.StartDegrees)
                .SequenceEqual(model.Groups.Select(group => group.StartDegrees)),
            "Another hex gets other start angles"
        );

        // One angle for each group and two for each world, in order.
        var rolls = 0;
        var fixedModel = Orrery.Build(
            system,
            () =>
            {
                rolls++;
                return .5;
            }
        );
        Check(
            rolls
                == system.Groups.Count
                    + 2 * placedWorlds.Count
                    + system.Groups.Count(group => group.Stars.Count > 1),
            "Each group rolls one angle, each world two, and each group of more than one star one more"
        );
        Check(
            fixedModel.Groups.All(group => group.StartDegrees == 180)
                && fixedModel.Worlds.All(world =>
                    world.StartDegrees == 180 && world.RotationStartDegrees == 180
                ),
            "A roll of a half is 180 degrees"
        );
        Check(
            model.Groups[0].Stars.Select(star => star.Colour).SequenceEqual(["F"])
                && model
                    .Groups.Skip(1)
                    .SelectMany(group => group.Stars)
                    .Select(star => star.Colour)
                    .SequenceEqual(["BD", "M"]),
            "Stars are coloured as the Stars and Orbits dialog colours them"
        );
        Check(
            model.Worlds.Single(world => world.Style == "main").Name
                == placedWorlds.Single(world => world.IsMainWorld).Name,
            "The main world has the main style"
        );
        Check(
            Orrery.Describe(World("Nowhere", "0101", "X000000-0", "000", "1", "", ""))
                is { Known: false, Groups.Count: 0 },
            "No stellar data, no orrery"
        );

        Check(
            model.Groups.Zip(system.Groups).All(pair => pair.First.Orbit == pair.Second.Orbit),
            "Each group carries its orbit number for the linear scale"
        );
        Check(
            model
                .Worlds.Zip(system.Groups.SelectMany(group => group.Worlds))
                .All(pair =>
                    pair.First.Orbit
                        == (
                            pair.Second.IsSatellite
                                ? pair.Second.SatelliteOrbitNumber
                                : pair.Second.Orbit
                        )
                    && pair.First.IsDoublePlanet == pair.Second.IsDoublePlanet
                ),
            "Each world carries its star orbit, each satellite its satellite orbit, and the double-planet flag"
        );
        // A binary's stars turn about their centre of mass, half the first orbit apart.
        var pairWorld = World("Pair", "0303", "X000000-0", "000", "1", "M1 V M1 V", "");
        var pairSystem = WorldPlacement.Describe(pairWorld);
        var pairModel = Orrery.Describe(pairWorld);
        Check(
            Orrery.PairSeparationAu(pairSystem.Groups[0])
                == StarOrbits.OrbitDistanceAu(StarOrbits.FirstOrbit) / 2,
            "A pair of small stars is half orbit 0 apart"
        );
        Check(
            pairModel.Groups[0].PairPeriodDays
                == OrbitalPeriods.StarOrbitDays(
                    Orrery.PairSeparationAu(pairSystem.Groups[0]),
                    pairSystem.Groups[0].SolarMasses
                )
                && pairModel.Groups[0].PairPeriodDays is > 1 and < 100,
            "A pair's period is Kepler's, from that separation and their mass together: days for two M1 V stars"
        );
        Check(
            pairModel.Groups[0].PairStartDegrees is >= 0 and < 360
                && pairModel.Groups[0].PairStartDegrees
                    == Orrery.Describe(pairWorld).Groups[0].PairStartDegrees,
            "A pair's start angle is seeded"
        );
        var giantPairWorld = World("Giants", "0404", "X000000-0", "000", "1", "K9 II M6 II", "");
        var giantPair = WorldPlacement.Describe(giantPairWorld);
        var giantPrecluded = WorldPlacement.PrecludedOrbit(giantPair.Groups[0]);
        Check(
            giantPair.Groups[0].Stars.Count == 2
                && giantPrecluded is { } precludedOrbit
                && Orrery.PairSeparationAu(giantPair.Groups[0])
                    == StarOrbits.OrbitDistanceAu(precludedOrbit + 1) / 2
                && Orrery.Describe(giantPairWorld).Groups[0].PrecludedOrbit == precludedOrbit,
            "A giant pair is half the orbit after its preclusion zone apart, and the model carries that zone"
        );
        Check(
            model.Groups.All(group => group.PrecludedOrbit is null),
            "Regina's stars preclude no orbits"
        );
        Check(
            model
                .Groups.Zip(system.Groups)
                .All(pair => pair.First.HabitableZone == pair.Second.HabitableZone)
                && model.Groups[0].HabitableZone is not null,
            "Each group carries its habitable zone, for the Orrery's shading"
        );
        Check(
            model.Groups.All(group =>
                (group.Stars.Count > 1) == (group.PairPeriodDays is not null)
            ),
            "Only a group of more than one star has a pair period"
        );
        Check(
            Orrery.PairPeriodDays(pairSystem.Groups[0]) == pairModel.Groups[0].PairPeriodDays
                && Orrery.PairPeriodDays(system.Groups[0]) is null,
            "The table's pair period is the Orrery's, and a single star has none"
        );
        // A double planet is drawn on the satellite orbit nearest half its separation.
        Check(
            Orrery.PairOrbit(18) == 16,
            "A far binary at orbit 18 (200 diameters) is drawn on orbit 16 (100)"
        );
        Check(
            Orrery.PairOrbit(9) == 8,
            "At orbit 9 (20 diameters) the pair is drawn on orbit 8 (10)"
        );
        Check(
            Orrery.PairOrbit(3) == 1,
            "Half way between two orbits, the inner one: orbit 3 (3) is drawn on orbit 1"
        );
        Check(Orrery.PairOrbit(1) == 1, "A pair is never drawn inside Ay");
        Check(
            Orrery.PairOrbit(26) == 22,
            "At Zee (1,000 diameters) the pair is drawn on orbit 22 (500)"
        );
        Check(
            model.Worlds.All(world =>
                world.PairOrbit
                == (
                    world.IsDoublePlanet && world.Orbit is { } number
                        ? Orrery.PairOrbit(number)
                        : null
                )
            ),
            "Only a double planet's satellite carries a pair orbit"
        );
        Check(
            Orrery
                .Describe(World("Giant", "0202", "X000000-0", "000", "1", "M5 III", ""))
                .Groups[0]
                .Stars[0]
                .SurfaceOrbit == 5,
            "A giant's surface is at the orbit the surface table gives: orbit 5 for M5 III"
        );
        Check(
            model.Groups.SelectMany(group => group.Stars).All(star => star.SurfaceOrbit is null),
            "Regina's stars engulf no orbits, so they have no surface orbit"
        );

        Console.WriteLine(
            "Orrery: the epoch, the model's groups, stars and worlds, ids and parents, seeded start angles and their roll order, colours and styles, orbit numbers and double planets, binary periods, giant surfaces, and unknown stellar data passed."
        );
    }
}
