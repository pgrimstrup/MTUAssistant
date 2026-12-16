using MTU.Core;

/// <summary>World placement: habitable zones, the placement chart, the main world, rotation around
/// the stars, taken and closed orbits, and pinned systems.</summary>
public static class WorldPlacementChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        static Func<int> Dice(params int[] rolls)
        {
            var queue = new Queue<int>(rolls);
            return () =>
                queue.Count > 0
                    ? queue.Dequeue()
                    : throw new Exception("The check ran out of dice");
        }
        static SelectedWorld World(
            string stellar,
            string pbg = "000",
            string w = "1",
            string remarks = "",
            string uwp = "A788899-C"
        ) => new("Test", "Test sector", "0101", uwp, pbg, w, stellar, remarks, "", null, "Test");

        // Places the stars with starDice (Close, Near, Far) and the worlds with the other dice.
        static StarOrbitData Placed(
            SelectedWorld world,
            int[] starDice,
            int[] orbitDice,
            int[]? typeDice = null,
            int[]? countDice = null
        ) =>
            WorldPlacement.Place(
                StarOrbits.Place(SystemDataLookup.ParseStars(world.Stellar).Stars, Dice(starDice)),
                SystemDataLookup.Describe(world),
                Dice(orbitDice),
                Dice(typeDice ?? []),
                Dice(countDice ?? [])
            );

        // A group's worlds as "orbit:type", innermost first. * is the main world and ^ the world
        // a satellite main world orbits. The other satellites are left out; Moons lists them.
        static string Worlds(StarGroup group) =>
            string.Join(
                ", ",
                group
                    .Worlds.Where(world => !world.IsSatellite || world.IsMainWorld)
                    .Select(world =>
                        $"{world.Orbit}:{world.Type}{(world.IsMainWorld ? "*" : "")}{(world.HostsMainWorld ? "^" : "")}"
                    )
            );
        static string Names(StarGroup group) =>
            string.Join(
                ", ",
                group
                    .Worlds.Where(world => !world.IsSatellite || world.IsMainWorld)
                    .Select(world => world.Name)
            );

        // A group's satellites as "name:type:band", and its ringed worlds as "name:rings".
        static string Moons(StarGroup group) =>
            string.Join(
                ", ",
                group
                    .Worlds.Where(world => world.IsSatellite)
                    .Select(world =>
                        $"{world.Name}:{world.Type}{(world.IsMainWorld ? "*" : "")}:{world.Band}"
                    )
            );
        // A group's worlds and satellites as "name=size", with "double" for a double planet.
        static string Sizes(StarGroup group) =>
            string.Join(
                ", ",
                group.Worlds.Select(world =>
                    $"{world.Name}={(world.Size is { } size ? WorldPlacement.SizeCode(size) : "?")}{(world.IsDoublePlanet ? " double" : "")}"
                )
            );
        // A group's worlds and satellites as "name=UWP", with "-" where there is none.
        static string Uwps(StarGroup group) =>
            string.Join(", ", group.Worlds.Select(world => $"{world.Name}={world.Uwp ?? "-"}"));
        // A group's satellites as "name=orbit number:distance", the distance as it is shown.
        static string Distances(StarGroup group) =>
            string.Join(
                ", ",
                group
                    .Worlds.Where(world => world.IsSatellite)
                    .Select(world =>
                        $"{world.Name}={world.SatelliteOrbitNumber}:{(world.SatelliteDistanceKm is { } km ? WorldPlacement.SatelliteDistanceText(km) : "?")}"
                    )
            );
        static string Rings(StarGroup group) =>
            string.Join(
                ", ",
                group
                    .Worlds.Where(world => world.Rings > 0)
                    .Select(world => $"{world.Name}:{world.Rings}")
            );
        static int? Surface(string stellar) =>
            WorldPlacement.SurfaceOrbit(SystemDataLookup.ParseStars(stellar).Stars[0]);
        static int Zone(string stellar) =>
            WorldPlacement.HabitableZone(SystemDataLookup.ParseStars(stellar).Stars[0]);

        // HOUSE RULE: a pair's habitable zone is its brightest star's, moved out for the other's light.
        static StarGroup Pair(string stellar) =>
            Placed(World(stellar), [1, 1, 1], []).Groups[0] is { Stars.Count: 2 } group
                ? group
                : throw new Exception($"{stellar} is not a Primary pair");
        Check(
            WorldPlacement.GroupHabitableZone(Placed(World("G2 V"), [1, 1, 1], []).Groups[0]) == 3
                && WorldPlacement.GroupHabitableZone(Pair("G4 V G4 V")) == 4,
            "A single star keeps its habitable zone; two equal G4 V stars move it out from 3 to 4"
        );
        var sunPair = Pair("G2 V G2 V");
        var sunWithDwarf = sunPair with
        {
            Stars = [sunPair.Stars[0], Placed(World("D"), [1, 1, 1], []).Groups[0].Stars[0]],
        };
        Check(
            WorldPlacement.GroupHabitableZone(Pair("A0 V A3 V")) == 7
                && WorldPlacement.GroupHabitableZone(Pair("F7 V M2 V")) == 4
                && WorldPlacement.GroupHabitableZone(sunWithDwarf) == 3,
            "A near-equal pair at a wide orbit step, an uneven pair and a white dwarf companion move nothing"
        );
        var brightSecond = Pair("F1 V G2 V");
        Check(
            WorldPlacement.GroupHabitableZone(
                brightSecond with
                {
                    Stars = [brightSecond.Stars[1], brightSecond.Stars[0]],
                }
            ) == WorldPlacement.GroupHabitableZone(brightSecond)
                && WorldPlacement.GroupHabitableZone(brightSecond) == Zone("F1 V"),
            "The brighter star gives the zone, whichever is listed first"
        );
        Check(
            WorldPlacement.NearestOrbit(0.2 * Math.Sqrt(2)) == 0
                && WorldPlacement.NearestOrbit(Math.Sqrt(2)) == 4
                && WorldPlacement.NearestOrbit(1) == 3
                && WorldPlacement.GroupHabitableZone(Pair("M1 V M1 V")) == 0,
            "The nearest orbit on a log scale, the inner of two equally near: two M1 V stars stay at orbit 0"
        );
        Check(
            OrbitalPeriods.StarLuminosity(SystemDataLookup.ParseStars("G2 V").Stars[0])
                is > .8
                    and < 1.3
                && OrbitalPeriods.StarLuminosity(SystemDataLookup.ParseStars("D").Stars[0]) == 0
                && OrbitalPeriods.StarLuminosity(SystemDataLookup.ParseStars("BD").Stars[0]) == 0,
            "A rough luminosity: about 1 for the Sun's type, none for white and brown dwarfs"
        );

        // Habitable zone orbits.
        Check(
            Zone("O5 V") == 11
                && Zone("B5 V") == 9
                && Zone("A5 V") == 7
                && Zone("F5 V") == 4
                && Zone("G2 V") == 3
                && Zone("K5 V") == 2
                && Zone("M0 V") == 0,
            "Habitable zone orbits of the main sequence"
        );
        Check(
            Zone("O5 IA") == 15
                && Zone("A5 IA") == 12
                && Zone("F5 IA") == 11
                && Zone("A5 IB") == 11
                && Zone("M5 IB") == 11
                && Zone("O5 II") == 14
                && Zone("M5 II") == 10
                && Zone("F5 III") == 6
                && Zone("K5 III") == 8
                && Zone("M5 III") == 9
                && Zone("B5 IV") == 10
                && Zone("G5 IV") == 5
                && Zone("F5 VI") == 3
                && Zone("G5 VI") == 2
                && Zone("K5 VI") == 1
                && Zone("M5 VI") == 0,
            "Habitable zone orbits of the other sizes"
        );
        Check(
            Zone("M5 IV") == 0 && Zone("A5 VI") == 7 && Zone("O5 VI") == 11,
            "A star the table is blank for falls back to size V"
        );
        Check(Zone("A5 IAB") == 11 && Zone("G5 I") == 10, "Iab and a plain I use the Ib orbit");
        Check(
            Zone("D") == 0
                && Zone("DA") == 0
                && Zone("M2 D") == 0
                && Zone("O2 D") == 1
                && Zone("BD") == 0
                && Zone("BH") == 0
                && Zone("NS") == 0,
            "White dwarfs, brown dwarfs and remnants have the innermost habitable zones"
        );

        // The Basic Placement Chart.
        Check(
            Enumerable
                .Range(2, 11)
                .Select(roll => WorldPlacement.GasGiantOffset(WorldType.LargeGasGiant, roll))
                .SequenceEqual([-3, -2, -1, 0, 1, 2, 3, 4, 5, 6, 7])
                && Enumerable
                    .Range(2, 11)
                    .Select(roll => WorldPlacement.GasGiantOffset(WorldType.SmallGasGiant, roll))
                    .SequenceEqual([-2, -1, 0, 1, 2, 3, 4, 5, 6, 7, 8])
                && Enumerable
                    .Range(2, 11)
                    .Select(roll => WorldPlacement.GasGiantOffset(WorldType.IceGiant, roll))
                    .SequenceEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]),
            "Gas giant columns: orbits relative to the habitable zone for 2D of 2 to 12"
        );
        Check(
            Enumerable
                .Range(2, 11)
                .Select(WorldPlacement.BeltOffset)
                .SequenceEqual([-1, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9]),
            "Belt column"
        );
        Check(
            Enumerable
                .Range(2, 11)
                .Select(WorldPlacement.World1Orbit)
                .SequenceEqual([10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9])
                && Enumerable
                    .Range(2, 11)
                    .Select(WorldPlacement.World2Orbit)
                    .SequenceEqual([17, 16, 15, 14, 13, 12, 11, 10, 9, 8, 7]),
            "World1 and World2 columns give orbits"
        );
        Check(
            Enumerable
                .Range(1, 6)
                .Select(roll => WorldPlacement.OtherWorldType(4, 3, roll))
                .SequenceEqual([
                    WorldType.Inferno,
                    WorldType.InnerWorld,
                    WorldType.BigWorld,
                    WorldType.StormWorld,
                    WorldType.RadWorld,
                    WorldType.Hospitable,
                ])
                && Enumerable
                    .Range(1, 6)
                    .Select(roll => WorldPlacement.OtherWorldType(5, 3, roll))
                    .SequenceEqual([
                        WorldType.Worldlet,
                        WorldType.IceWorld,
                        WorldType.BigWorld,
                        WorldType.IceWorld,
                        WorldType.RadWorld,
                        WorldType.IceWorld,
                    ])
                && WorldPlacement.OtherWorldType(0, 3, 1) == WorldType.Inferno,
            "Other worlds up to the orbit after the habitable zone use the inner table, the rest the outer"
        );

        // The main world.
        var alone = Placed(World("G2 V"), [1, 1, 1], []);
        Check(
            Worlds(alone.Groups[0]) == "3:MainWorld*"
                && alone.Groups[0].HabitableZone == 3
                && alone.Groups[0].Worlds[0].DistanceAu == 1
                && alone
                    is {
                        OtherWorldsRolled: false,
                        GasGiantsUnknown: false,
                        BeltsUnknown: false,
                        UnplacedWorlds: 0,
                    },
            "The main world takes the Primary's habitable zone"
        );

        // The main world's climate trade codes move it off the habitable zone: Hot and Tropic an
        // orbit in, Cold and Tundra an orbit out, Frozen two out. A Twilight Zone world is in
        // orbit 0 or 1.
        static string MainWorldAt(string stellar, string remarks) =>
            Worlds(Placed(World(stellar, remarks: remarks), [1, 1, 1], []).Groups[0]);
        Check(
            MainWorldAt("G2 V", "Ri Ho") == "2:MainWorld*"
                && MainWorldAt("G2 V", "Tr") == "2:MainWorld*"
                && MainWorldAt("G2 V", "Ho Tr") == "2:MainWorld*"
                && MainWorldAt("G2 V", "Co") == "4:MainWorld*"
                && MainWorldAt("G2 V", "Tu") == "4:MainWorld*"
                && MainWorldAt("G2 V", "Co Tu") == "4:MainWorld*"
                && MainWorldAt("G2 V", "Fr") == "5:MainWorld*"
                && MainWorldAt("G2 V", "Ni") == "3:MainWorld*",
            "Hot and Tropic are an orbit in, Cold and Tundra an orbit out, and Frozen two out"
        );
        Check(
            MainWorldAt("M0 V", "Ho") == "0:MainWorld*"
                && MainWorldAt("M0 V", "Tz") == "0:MainWorld*"
                && MainWorldAt("M0 V", "Co Tz") == "1:MainWorld*"
                && MainWorldAt("K5 V", "Tz") == "1:MainWorld*"
                && MainWorldAt("K5 V", "Ho Tz") == "1:MainWorld*"
                && MainWorldAt("G2 V", "Tz") == "1:MainWorld*"
                && MainWorldAt("G2 V", "Co Tz") == "1:MainWorld*",
            "There is no orbit inside orbit 0, and a Twilight Zone world is in orbit 0 or 1"
        );
        Check(
            Worlds(
                Placed(
                    World("G2 V", pbg: "001", w: "2", remarks: "Sa Co"),
                    [1, 1, 1],
                    [3, 3]
                ).Groups[0]
            ) == "4:LargeGasGiant^, 4:MainWorld*"
                && Worlds(
                    Placed(
                        World("G2 V", remarks: "As Co", uwp: "C000566-7"),
                        [1, 1, 1],
                        [1, 1]
                    ).Groups[0]
                ) == "2:AsteroidBelt*",
            "A satellite's host is moved by the climate codes; a belt main world is not"
        );
        Check(
            SystemDataLookup.Describe(World("G2 V", remarks: "Ho Tz"))
                is { MainWorldOrbitOffset: -1, MainWorldInTwilightZone: true }
                && SystemDataLookup.Describe(World("G2 V", remarks: "Fr Co")).MainWorldOrbitOffset
                    == 2
                && SystemDataLookup.Describe(World("G2 V", remarks: "(Hot) Frz"))
                    is { MainWorldOrbitOffset: 0, MainWorldInTwilightZone: false }
                && SystemDataLookup
                    .Describe(World("G2 V", remarks: "Lk Sa"))
                    .MainWorldIsCloseSatellite
                && !SystemDataLookup
                    .Describe(World("G2 V", remarks: "Sa"))
                    .MainWorldIsCloseSatellite,
            "The climate codes and the close satellite code are whole remarks"
        );

        // Gas giant, belt and other worlds around one star: a large gas giant (2D 6) at +3 (2D
        // 8), a belt at +1 (2D 4), a world in orbit 2 (2D 6), and the last world in orbit 12
        // (World2, 2D 7).
        var single = Placed(
            World("G2 V", pbg: "011", w: "5"),
            [1, 1, 1],
            [3, 3, 4, 4, 2, 2, 3, 3, 3, 4],
            [1, 2]
        );
        Check(
            Worlds(single.Groups[0])
                == "2:Inferno, 3:MainWorld*, 4:AsteroidBelt, 6:LargeGasGiant, 12:IceWorld",
            "Gas giants, belts and other worlds are placed in that order; the last world uses World2"
        );
        Check(
            single
                .Groups[0]
                .Worlds.Select(world => world.DistanceAu)
                .SequenceEqual([0.7, 1, 1.6, 5.2, 308]),
            "A world's distance is the distance of its orbit"
        );
        Check(
            Names(single.Groups[0]) == "A1, A2, A3, A4, A5",
            "Worlds are named for their star and numbered outwards from it"
        );

        // A taken orbit: the closest free orbit, and the outer one of two equally close.
        var crowded = Placed(
            World("G2 V", pbg: "002", w: "3"),
            [1, 1, 1],
            [6, 6, 2, 3, 1, 1, 2, 2]
        );
        Check(
            Worlds(crowded.Groups[0]) == "2:SmallGasGiant, 3:MainWorld*, 4:LargeGasGiant",
            "A world whose orbit is taken moves to the closest free orbit, outwards on a tie"
        );
        var small = Placed(
            World("G2 V", pbg: "003", w: "4"),
            [1, 1, 1],
            [1, 1, 3, 3, 1, 2, 1, 1, 1, 1, 6, 6]
        );
        Check(
            Worlds(small.Groups[0])
                == "3:MainWorld*, 4:IceGiant, 5:SmallGasGiant, 11:SmallGasGiant",
            "A 2D of 2 or 3 is a small gas giant, and every second small one is an ice giant"
        );

        // A satellite main world.
        var moon = Placed(
            World("G2 V", pbg: "002", w: "3", remarks: "Sa"),
            [1, 1, 1],
            [3, 3, 4, 4, 5, 5]
        );
        Check(
            Worlds(moon.Groups[0]) == "3:LargeGasGiant^, 3:MainWorld*, 8:LargeGasGiant"
                && moon.Groups[0].Worlds[1] is { IsSatellite: true, IsMainWorld: true }
                && moon.Groups[0].Worlds[0] is { IsSatellite: false, IsMainWorld: false },
            "A satellite main world orbits one of the gas giants, placed in the habitable zone"
        );
        Check(
            Names(moon.Groups[0]) == "A1, A1A, A2",
            "A satellite is named for the world it orbits, with a letter"
        );
        var locked = Placed(
            World("G2 V", pbg: "000", w: "3", remarks: "Lk"),
            [1, 1, 1],
            [6, 6],
            [4]
        );
        Check(
            Worlds(locked.Groups[0]) == "3:BigWorld^, 3:MainWorld*, 7:IceWorld",
            "With no gas giant it orbits a Big World, which is one of the other worlds"
        );
        var lonely = Placed(World("G2 V", pbg: "000", w: "1", remarks: "Sa"), [1, 1, 1], []);
        Check(
            Worlds(lonely.Groups[0]) == "3:BigWorld^, 3:MainWorld*" && lonely.UnplacedWorlds == 0,
            "With no other worlds either, a Big World is added for it"
        );

        // A belt main world.
        var belt = Placed(
            World("G2 V", pbg: "010", w: "2", remarks: "As", uwp: "C000566-7"),
            [1, 1, 1],
            [1, 1, 1, 1]
        );
        Check(
            Worlds(belt.Groups[0]) == "2:AsteroidBelt*, 3:AsteroidBelt",
            "A belt main world is placed as a belt, and the belts of PBG are placed as well"
        );

        // Satellites. The worlds are sized first (the Ice World rolls 3), because where a
        // satellite may go depends on its world's Size. A satellite rolls 1D for what it is,
        // its Size (from the size dice), and then its orbit: two dice read as 1 to 36 (the
        // first die counts sixes), counted round the orbits it is allowed. The main world
        // (habitable zone, 1D-4) rolls 6: two satellites. Both are over Size 2, so they have
        // orbits 4 to 26 (the main world's inclusion zone takes in all 26), and (1,4) is the
        // fourth of those, orbit 7, and (3,5) the seventeenth, orbit 20. The gas giant (1D-1)
        // rolls 1 twice, for two rings, and then 3: two satellites that both roll orbit 7, so
        // the second moves one out. The outer world (1D-3) rolls 2: none.
        static StarOrbitData WithMoons(
            StarOrbitData placed,
            int[] sizeDice,
            int[] moonDice,
            int[] moonSizeDice
        ) =>
            WorldPlacement.AddSatellites(
                WorldPlacement.AddWorldSizes(placed, Dice(sizeDice)),
                Dice(moonDice),
                Dice(moonSizeDice)
            );
        static StarOrbitData ThreeWorlds(params int[] moonSizeDice) =>
            WithMoons(
                Placed(World("G2 V", pbg: "001", w: "3"), [1, 1, 1], [3, 3, 4, 4, 6, 6], [2]),
                [2, 3],
                [6, 6, 1, 4, 1, 3, 5, 1, 1, 3, 4, 1, 4, 2, 1, 4, 2],
                moonSizeDice
            );
        var moons = ThreeWorlds(6, 6, 3, 2, 1, 2, 5, 5);
        Check(
            Worlds(moons.Groups[0]) == "3:MainWorld*, 6:LargeGasGiant, 7:IceWorld"
                && Moons(moons.Groups[0])
                    == "A1A:Hospitable:Close, A1B:Inferno:Far, A2A:StormWorld:Close, A2B:IceWorld:Close"
                && Rings(moons.Groups[0]) == "A2:2",
            "Satellites: how many, rings, close or far, what they are, and their letters outwards"
        );
        Check(
            moons
                .Groups[0]
                .Worlds.Where(world => world.IsSatellite)
                .All(world =>
                    world.Orbit == (world.Name.StartsWith("A1") ? 3 : 6)
                    && world.DistanceAu == (world.Name.StartsWith("A1") ? 1 : 5.2)
                ),
            "A satellite has the orbit and distance of its world"
        );
        // An inner world (1D-5) rolls 6 for one satellite; the main world rolls a ring and then
        // none; the outer world rolls a ring and then one satellite. The Inferno is Size 8 (or
        // 9) in orbit 0, so its inclusion zone ends at orbit 24 (or 23), and its satellite
        // rolls the fourteenth of its orbits from 4: orbit 17.
        static StarOrbitData FewMoons(int[] sizeDice, params int[] moonSizeDice) =>
            WithMoons(
                Placed(World("G2 V", pbg: "000", w: "3"), [1, 1, 1], [3, 4, 6, 6], [1, 2]),
                sizeDice,
                [6, 3, 3, 2, 4, 1, 3, 4, 1, 2, 1],
                moonSizeDice
            );
        var fewMoons = FewMoons([2, 3, 3], 1, 1, 1);
        Check(
            Worlds(fewMoons.Groups[0]) == "0:Inferno, 3:MainWorld*, 7:IceWorld"
                && Moons(fewMoons.Groups[0]) == "A1A:BigWorld:Far, A3A:Worldlet:Close"
                && Rings(fewMoons.Groups[0]) == "A2:1, A3:1",
            "Inner worlds have 1D-5 satellites, habitable zone worlds 1D-4 and outer worlds 1D-3"
        );
        Check(
            Enumerable
                .Range(1, 6)
                .Select(roll => WorldPlacement.SatelliteType(4, 3, roll))
                .SequenceEqual([
                    WorldType.Inferno,
                    WorldType.InnerWorld,
                    WorldType.BigWorld,
                    WorldType.StormWorld,
                    WorldType.RadWorld,
                    WorldType.Hospitable,
                ])
                && Enumerable
                    .Range(1, 6)
                    .Select(roll => WorldPlacement.SatelliteType(5, 3, roll))
                    .SequenceEqual([
                        WorldType.Worldlet,
                        WorldType.IceWorld,
                        WorldType.BigWorld,
                        WorldType.StormWorld,
                        WorldType.RadWorld,
                        WorldType.IceWorld,
                    ]),
            "The satellites of inner and habitable zone worlds, and of outer worlds"
        );
        // Sizes. The main world has its UWP's (7), a gas giant its roll on the gas giant table
        // (2D 6 is R) and the rest roll by kind. A satellite has the Size it rolled until it is
        // fitted to its world: one that rolled as large as its world, or larger, is cut down
        // to one less; only the first may have rolled exactly its world's Size, which makes the
        // two a double planet.
        Check(
            Sizes(moons.Groups[0]) == "A1=7, A1A=C, A1B=8, A2=R, A2A=3, A2B=8, A3=3",
            "A satellite has the Size it rolled until it is fitted to its world"
        );
        // A1A rolls 10, so rolls again as 1D+9 for 12, and is cut down to 6. A1B, an Inferno,
        // rolls 8 and is cut down to 6; an Inferno can't orbit the main world, and this one is
        // in the habitable zone, so it becomes an Inner World. PlacedWorld.RolledType keeps
        // what it rolled.
        var sizedMoons = WorldPlacement.FitSatellites(moons);
        Check(
            Sizes(sizedMoons.Groups[0]) == "A1=7, A1A=6, A1B=6, A2=R, A2A=3, A2B=8, A3=3"
                && Moons(sizedMoons.Groups[0])
                    == "A1A:Hospitable:Close, A1B:InnerWorld:Far, A2A:StormWorld:Close, A2B:IceWorld:Close",
            "A satellite that rolls larger than its world is cut down to one less, and a standard Size of 10 is rolled again"
        );
        Check(
            string.Join(
                ", ",
                sizedMoons
                    .Groups[0]
                    .Worlds.Where(world => world.RolledType is not null)
                    .Select(world => $"{world.Name}:{world.RolledType}")
            ) == "A1B:Inferno",
            "A satellite that changed kind remembers the kind it rolled"
        );
        Check(
            Sizes(WorldPlacement.FitSatellites(ThreeWorlds(4, 5, 1, 1, 2, 5, 5)).Groups[0])
                == "A1=7, A1A=7 double, A1B=6, A2=R, A2A=3, A2B=8, A3=3",
            "A first satellite that rolls exactly its world's Size is a double planet; the second may not be"
        );
        // Inferno 6+1D, Big World 2D+7, Worldlet 1D-3. The Big World satellite is cut down to
        // 7, under the least a Big World can be, and is inside the habitable zone, so it
        // becomes an Inner World.
        var sizedFewMoons = WorldPlacement.FitSatellites(fewMoons);
        Check(
            Sizes(sizedFewMoons.Groups[0]) == "A1=8, A1A=7, A2=7, A3=4, A3A=0"
                && Moons(sizedFewMoons.Groups[0]) == "A1A:InnerWorld:Far, A3A:Worldlet:Close",
            "Inferno 6+1D, Big World 2D+7, Worldlet 1D-3 (never below 0), the rest 2D-2"
        );
        var twins = WorldPlacement.FitSatellites(FewMoons([3, 3, 3], 1, 1, 1));
        Check(
            Sizes(twins.Groups[0]) == "A1=9, A1A=9 double, A2=7, A3=4, A3A=0"
                && Moons(twins.Groups[0]) == "A1A:BigWorld:Far, A3A:Worldlet:Close",
            "A double planet's satellite keeps its kind when its Size still suits it"
        );
        // The Ice World A3 rolls 2D-2 of 0 and is still an Ice World: Inner Worlds and Ice
        // Worlds go down to Size 0. Its satellite is cut down to 0 with it.
        var tiny = WorldPlacement.FitSatellites(FewMoons([2, 1, 1], 1, 1, 4));
        Check(
            Sizes(tiny.Groups[0]) == "A1=8, A1A=7, A2=7, A3=0, A3A=0"
                && Worlds(tiny.Groups[0]) == "0:Inferno, 3:MainWorld*, 7:IceWorld"
                && Moons(tiny.Groups[0]) == "A1A:InnerWorld:Far, A3A:Worldlet:Close",
            "A world that rolls Size 0 keeps its kind"
        );
        // The GM's example: a Worldlet with three satellites. They are cut down to less than
        // the Worldlet and are all Worldlets. Around a Size 0 Worldlet they are all Size 0.
        static StarOrbitData WorldletMoons(int worldletDie) =>
            WithMoons(
                Placed(World("G2 V", pbg: "000", w: "2"), [1, 1, 1], [6, 6], [1]),
                [worldletDie],
                [1, 6, 3, 1, 3, 2, 2, 2, 1, 4, 4],
                [3, 3, 6, 6, 1, 2]
            );
        var worldletMoons = WorldletMoons(6);
        Check(
            Worlds(worldletMoons.Groups[0]) == "3:MainWorld*, 7:Worldlet"
                && Moons(worldletMoons.Groups[0])
                    == "A2A:BigWorld:Close, A2B:IceWorld:Close, A2C:Worldlet:Far",
            "A Worldlet with three satellites"
        );
        var sizedWorldlet = WorldPlacement.FitSatellites(worldletMoons);
        Check(
            Sizes(sizedWorldlet.Groups[0]) == "A1=7, A2=3, A2A=2, A2B=2, A2C=0"
                && Moons(sizedWorldlet.Groups[0])
                    == "A2A:Worldlet:Close, A2B:Worldlet:Close, A2C:Worldlet:Far"
                && Sizes(WorldPlacement.FitSatellites(WorldletMoons(1)).Groups[0])
                    == "A1=7, A2=0, A2A=0, A2B=0, A2C=0",
            "A Worldlet's satellites are smaller Worldlets; nothing is smaller than Size 0"
        );
        // What a satellite is once it has been fitted to its world. The last argument says
        // whether its world is an outer world (two or more orbits beyond the habitable zone).
        static WorldType Fitted(WorldType type, int size, WorldType world, bool outer) =>
            WorldPlacement.FittedType(type, size, world, outer);
        Check(
            Fitted(WorldType.BigWorld, 2, WorldType.Worldlet, false) == WorldType.Worldlet
                && Fitted(WorldType.IceWorld, 1, WorldType.Worldlet, true) == WorldType.Worldlet
                && Fitted(WorldType.Hospitable, 0, WorldType.Worldlet, false) == WorldType.Worldlet,
            "The satellites of a Worldlet are Worldlets"
        );
        Check(
            Fitted(WorldType.RadWorld, 4, WorldType.Hospitable, false) == WorldType.InnerWorld
                && Fitted(WorldType.RadWorld, 4, WorldType.Hospitable, true) == WorldType.IceWorld
                && Fitted(WorldType.BigWorld, 3, WorldType.IceWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.Inferno, 5, WorldType.InnerWorld, false) == WorldType.InnerWorld
                && Fitted(WorldType.StormWorld, 6, WorldType.MainWorld, false)
                    == WorldType.InnerWorld
                && Fitted(WorldType.StormWorld, 6, WorldType.MainWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.BigWorld, 1, WorldType.IceWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.Inferno, 0, WorldType.Hospitable, false)
                    == WorldType.InnerWorld,
            "Big, Rad, Storm and Inferno Worlds orbit only their own four kinds; elsewhere they are Inner Worlds or Ice Worlds"
        );
        Check(
            Fitted(WorldType.BigWorld, 9, WorldType.RadWorld, false) == WorldType.BigWorld
                && Fitted(WorldType.BigWorld, 8, WorldType.RadWorld, false) == WorldType.InnerWorld
                && Fitted(WorldType.BigWorld, 8, WorldType.Inferno, true) == WorldType.IceWorld
                && Fitted(WorldType.BigWorld, 6, WorldType.StormWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.BigWorld, 8, WorldType.BigWorld, false) == WorldType.InnerWorld
                && Fitted(WorldType.Inferno, 7, WorldType.BigWorld, false) == WorldType.Inferno
                && Fitted(WorldType.Inferno, 6, WorldType.RadWorld, false) == WorldType.InnerWorld
                && Fitted(WorldType.Inferno, 6, WorldType.RadWorld, true) == WorldType.IceWorld,
            "A Big World cut down under Size 9, or an Inferno under Size 7, is an Inner World, or an Ice World beyond the habitable zone"
        );
        Check(
            Fitted(WorldType.RadWorld, 2, WorldType.StormWorld, false) == WorldType.RadWorld
                && Fitted(WorldType.StormWorld, 2, WorldType.RadWorld, true) == WorldType.StormWorld
                && Fitted(WorldType.RadWorld, 1, WorldType.StormWorld, false)
                    == WorldType.InnerWorld
                && Fitted(WorldType.StormWorld, 0, WorldType.BigWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.Inferno, 1, WorldType.RadWorld, false) == WorldType.InnerWorld
                && Fitted(WorldType.BigWorld, 1, WorldType.RadWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.BigWorld, 0, WorldType.RadWorld, false) == WorldType.InnerWorld,
            "A Rad World or Storm World cut down under Size 2 is an Inner World or an Ice World too, and nothing becomes a Worldlet for being small"
        );
        Check(
            Fitted(WorldType.RadWorld, 5, WorldType.BigWorld, false) == WorldType.RadWorld
                && Fitted(WorldType.BigWorld, 10, WorldType.LargeGasGiant, true)
                    == WorldType.BigWorld
                && Fitted(WorldType.Inferno, 8, WorldType.IceGiant, true) == WorldType.Inferno
                && Fitted(WorldType.Hospitable, 3, WorldType.BigWorld, false)
                    == WorldType.Hospitable
                && Fitted(WorldType.Worldlet, 1, WorldType.Inferno, false) == WorldType.Worldlet
                && Fitted(WorldType.IceWorld, 4, WorldType.Hospitable, true) == WorldType.IceWorld,
            "Other kinds keep their kind, and any kind may orbit a gas giant"
        );
        Check(
            Fitted(WorldType.Hospitable, 0, WorldType.Hospitable, false) == WorldType.Hospitable
                && Fitted(WorldType.Hospitable, 1, WorldType.IceWorld, true) == WorldType.Hospitable
                && Fitted(WorldType.IceWorld, 0, WorldType.IceWorld, true) == WorldType.IceWorld
                && Fitted(WorldType.InnerWorld, 0, WorldType.MainWorld, false)
                    == WorldType.InnerWorld
                && Fitted(WorldType.InnerWorld, 1, WorldType.BigWorld, false)
                    == WorldType.InnerWorld
                && Fitted(WorldType.Worldlet, 0, WorldType.Hospitable, true) == WorldType.Worldlet,
            "Hospitable worlds, Ice Worlds, Inner Worlds and Worldlets go down to Size 0, so they keep their kind however far they are cut down"
        );
        Check(
            WorldPlacement.SizeCode(0) == "0"
                && WorldPlacement.SizeCode(9) == "9"
                && WorldPlacement.SizeCode(10) == "A"
                && WorldPlacement.SizeCode(17) == "H"
                && WorldPlacement.SizeCode(18) == "J"
                && WorldPlacement.SizeCode(20) == "L"
                && WorldPlacement.SizeCode(31) == "X",
            "Sizes are written as in a UWP, without I or O"
        );

        // UWPs. Each kind of world has its own way of being generated.
        static string Uwp(WorldType type, int size, int? mostPopulation, params int[] rolls) =>
            WorldPlacement.Profile(type, size, mostPopulation, Dice(rolls));
        Check(
            Uwp(WorldType.Hospitable, 6, 7, 3, 3, 5, 2, 4, 4, 2, 3, 4, 1, 2, 3) == "F669658-6",
            "A standard world: Atmosphere, Hydrographics, Population, Government, Law, spaceport and Tech Level"
        );
        Check(
            Uwp(WorldType.Hospitable, 6, 3, 3, 3, 5, 2, 4, 4, 2, 3, 4, 1, 2, 3) == "H669325-5",
            "No world has more than the main world's Population less 1"
        );
        Check(
            Uwp(WorldType.BigWorld, 12, null, 1, 1, 2, 2, 6, 6, 5, 5, 6, 1, 6, 1, 6, 1)
                == "FCC8DFJ-7",
            "A Population of 10 is rolled again as 2D+3; Government stops at F and Law at J"
        );
        Check(
            Uwp(WorldType.Hospitable, 7, null, 3, 3, 3, 3, 6, 5, 5, 1, 3, 3, 1, 3) == "F7779DD-4"
                && Uwp(WorldType.Hospitable, 2, null, 1, 4, 3, 3, 2, 2, 3, 3, 3, 3, 6, 6)
                    == "Y200222-9",
            "Tech Level modifiers, and an Atmosphere or Hydrographics below 0 is 0"
        );
        Check(
            Uwp(WorldType.Inferno, 9, 7) == "Y9B0000-0"
                && Uwp(WorldType.RadWorld, 7, 7, 4, 2, 3, 3) == "Y799000-0",
            "An Inferno is YSB0000-0 and a Rad World StSAH000-0"
        );
        Check(
            Uwp(WorldType.IceWorld, 5, null, 3, 4, 3, 3, 5, 4, 1, 3, 2, 2, 1, 2) == "Y544100-4"
                && Uwp(WorldType.IceWorld, 5, null, 3, 4, 3, 3, 3, 3) == "Y544000-0",
            "An Ice World has Population less 6; a world with nobody on it has no government, law, tech or spaceport"
        );
        Check(
            Uwp(WorldType.InnerWorld, 4, null, 3, 3, 4, 2, 6, 4, 3, 3, 3, 3, 1, 4) == "G442444-6",
            "An Inner World has Hydrographics and Population less 4"
        );
        Check(
            Uwp(WorldType.StormWorld, 8, null, 3, 3, 3, 3, 6, 5, 4, 2, 1, 1, 3, 1) == "Y8C4355-4",
            "A Storm World has Atmosphere plus 4, Hydrographics less 4 and Population less 6"
        );
        Check(
            Uwp(WorldType.AsteroidBelt, 0, null, 4, 3, 3, 3, 2, 4, 1, 2) == "F000553-8"
                && Uwp(WorldType.Worldlet, 0, null, 1, 1, 1, 1, 1, 1) == "Y000000-0",
            "A belt is St000PGL-T, and a Size 0 world has no atmosphere or water"
        );
        // A satellite's Population has a modifier for where its world is: less 4 two or more
        // orbits inside the habitable zone or two or more beyond it, less 2 in between. It adds
        // to the kind's own.
        static string MoonUwp(WorldType type, int size, int modifier, params int[] rolls) =>
            WorldPlacement.Profile(type, size, null, Dice(rolls), modifier);
        Check(
            MoonUwp(WorldType.Hospitable, 6, -2, 3, 3, 5, 2, 4, 4, 2, 3, 4, 1, 2, 3) == "H669436-5"
                && MoonUwp(WorldType.Hospitable, 6, -4, 3, 3, 5, 2, 4, 4, 2, 3, 4, 1, 2, 3)
                    == "Y669214-5"
                && MoonUwp(WorldType.IceWorld, 5, -2, 3, 4, 3, 3, 6, 5, 3, 3, 3, 3, 2, 2)
                    == "Y544111-3"
                && MoonUwp(WorldType.InnerWorld, 6, -4, 3, 3, 5, 2, 4, 4) == "Y665000-0",
            "A satellite's Population modifier adds to its kind's"
        );
        // A satellite that changed kind when it was fitted keeps the modifier of the kind it
        // rolled where that is the larger: the numbers here are what is taken off beyond the
        // modifier of the kind it is now. The habitable zone is orbit 3.
        static int MoonModifier(WorldType rolled, WorldType fitted, int orbit) =>
            WorldPlacement.SatellitePopulationModifier(rolled, fitted, orbit, 3);
        Check(
            MoonModifier(WorldType.Hospitable, WorldType.Hospitable, 1) == -4
                && MoonModifier(WorldType.Hospitable, WorldType.Hospitable, 2) == -2
                && MoonModifier(WorldType.IceWorld, WorldType.IceWorld, 4) == -2
                && MoonModifier(WorldType.IceWorld, WorldType.IceWorld, 5) == -4
                && MoonModifier(WorldType.InnerWorld, WorldType.InnerWorld, 0) == -4,
            "A satellite's Population modifier for where its world is"
        );
        Check(
            MoonModifier(WorldType.StormWorld, WorldType.InnerWorld, 3) == -4
                && MoonModifier(WorldType.IceWorld, WorldType.Worldlet, 5) == -10
                && MoonModifier(WorldType.InnerWorld, WorldType.Worldlet, 0) == -8
                && MoonModifier(WorldType.StormWorld, WorldType.Worldlet, 3) == -8
                && MoonModifier(WorldType.StormWorld, WorldType.IceWorld, 5) == -4,
            "A satellite that changed kind keeps the Population modifier of the kind it rolled"
        );
        Check(
            MoonModifier(WorldType.BigWorld, WorldType.InnerWorld, 3) == -2
                && MoonModifier(WorldType.BigWorld, WorldType.IceWorld, 5) == -4
                && MoonModifier(WorldType.Inferno, WorldType.InnerWorld, 3) == -2
                && MoonModifier(WorldType.RadWorld, WorldType.IceWorld, 5) == -4
                && MoonModifier(WorldType.BigWorld, WorldType.Worldlet, 5) == -4,
            "A kind with no Population modifier to keep leaves the new kind's as it is"
        );
        // A satellite has at most the main world's Population less 2. One that rolled an
        // Inferno or a Rad World and became another kind has nobody on it.
        Check(
            WorldPlacement.SatelliteMostPopulation(WorldType.Hospitable, 8) == 6
                && WorldPlacement.SatelliteMostPopulation(WorldType.BigWorld, 8) == 6
                && WorldPlacement.SatelliteMostPopulation(WorldType.StormWorld, 1) == 0
                && WorldPlacement.SatelliteMostPopulation(WorldType.IceWorld, null) is null
                && WorldPlacement.SatelliteMostPopulation(WorldType.Inferno, 8) == 0
                && WorldPlacement.SatelliteMostPopulation(WorldType.RadWorld, 8) == 0
                && WorldPlacement.SatelliteMostPopulation(WorldType.RadWorld, null) == 0,
            "A satellite's Population limit, and none for one that rolled an Inferno or a Rad World"
        );
        // The main world's two satellites both roll 15, less 2 for where they are. A1A, a
        // Hospitable world, is capped at 6. A1B rolled an Inferno and became an Inner World,
        // so it has nobody on it.
        Check(
            Uwps(
                WorldPlacement
                    .AddProfiles(
                        sizedMoons,
                        Dice([
                            .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1 },
                            .. new[] { 3, 3, 3, 3, 6, 6, 6, 6 },
                            .. new[] { 3, 3, 3, 3, 1, 1 },
                            .. new[] { 3, 3, 3, 3, 1, 1 },
                            .. new[] { 3, 3, 3, 3, 1, 1 },
                        ])
                    )
                    .Groups[0]
            )
                == "A1=A788899-C, A1A=G666666-1, A1B=Y662000-0, A2=-, A2A=Y373000-0, A2B=Y888000-0, A3=Y333000-0",
            "A satellite that rolled an Inferno stays uninhabited as an Inner World"
        );
        // The Worldlet A2 beyond the habitable zone, and its three Worldlet satellites, which
        // are less 4 for where they are. A2A and A2B both roll 15. A2A rolled a Big World: 11,
        // capped at 6. A2B rolled an Ice World and keeps its less 6: 5.
        Check(
            Uwps(
                WorldPlacement
                    .AddProfiles(
                        sizedWorldlet,
                        Dice([
                            .. new[] { 3, 3, 3, 3, 1, 1 },
                            .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1 },
                            .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1 },
                            .. new[] { 1, 1, 1, 1, 2, 3 },
                        ])
                    )
                    .Groups[0]
            ) == "A1=A788899-C, A2=Y333000-0, A2A=G222666-3, A2B=H222555-5, A2C=Y000000-0",
            "A satellite that became a Worldlet keeps the Population modifier of the Ice World it rolled"
        );
        // A world two or more Tech Levels above the main world rolls 2D+2 for a starport: up
        // to 4 is A, 5-6 B, 7-8 C, 9 D, 10-11 E, and 12 or more is none, which leaves the
        // spaceport. The standard world above is Tech Level 6.
        static string PortUwp(int mainWorldTech, params int[] starportRolls) =>
            WorldPlacement.Profile(
                WorldType.Hospitable,
                6,
                7,
                Dice([3, 3, 5, 2, 4, 4, 2, 3, 4, 1, 2, 3, .. starportRolls]),
                0,
                mainWorldTech
            );
        Check(
            PortUwp(4, 1, 1) == "A669658-6"
                && PortUwp(4, 1, 2) == "B669658-6"
                && PortUwp(4, 2, 2) == "B669658-6"
                && PortUwp(4, 2, 3) == "C669658-6"
                && PortUwp(4, 3, 3) == "C669658-6"
                && PortUwp(4, 3, 4) == "D669658-6"
                && PortUwp(4, 4, 4) == "E669658-6"
                && PortUwp(4, 4, 5) == "E669658-6",
            "A world two Tech Levels above the main world rolls 2D+2 for a starport, and keeps its Tech Level"
        );
        Check(
            PortUwp(4, 5, 5) == "F669658-6"
                && PortUwp(4, 6, 6) == "F669658-6"
                && PortUwp(0, 6, 6) == "F669658-6"
                && WorldPlacement.Profile(
                    WorldType.Hospitable,
                    2,
                    null,
                    Dice(1, 4, 3, 3, 2, 2, 3, 3, 3, 3, 6, 6, 6, 5),
                    0,
                    7
                ) == "Y200222-9"
                && WorldPlacement.Profile(
                    WorldType.Hospitable,
                    2,
                    null,
                    Dice(1, 4, 3, 3, 2, 2, 3, 3, 3, 3, 6, 6, 3, 4),
                    0,
                    7
                ) == "D200222-9",
            "A starport roll of 12 or more leaves the spaceport"
        );
        // One Tech Level above the main world, or an unknown main world Tech Level, is no
        // roll: the starport dice (which would give an A) are left alone.
        Check(
            PortUwp(5, 1, 1) == "F669658-6"
                && PortUwp(6, 1, 1) == "F669658-6"
                && PortUwp(12, 1, 1) == "F669658-6"
                && WorldPlacement.Profile(
                    WorldType.Hospitable,
                    6,
                    7,
                    Dice(3, 3, 5, 2, 4, 4, 2, 3, 4, 1, 2, 3, 1, 1)
                ) == "F669658-6"
                && WorldPlacement.Profile(
                    WorldType.IceWorld,
                    5,
                    null,
                    Dice(3, 4, 3, 3, 3, 3, 1, 1),
                    0,
                    0
                ) == "Y544000-0",
            "No starport roll below two Tech Levels above the main world, without a main world Tech Level, or with nobody there"
        );
        // The main world keeps the UWP in the data, and a gas giant has none. The main world
        // (Population 8) caps the worlds at 7 and the satellites at 6. A1A, a satellite well
        // inside the habitable zone, rolls 15, less 4 for an Inner World and 4 for where it is:
        // 7, capped at 6. A3 rolls 15, less 6 for an Ice World: 9, capped at 7. A3A, a
        // satellite beyond the habitable zone, rolls 8 less 4.
        var profiled = WorldPlacement.AddProfiles(
            sizedFewMoons,
            Dice([
                .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1 },
                .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1 },
                .. new[] { 1, 1, 1, 1, 5, 5, 3, 3, 3, 3, 1, 1 },
            ])
        );
        Check(
            Uwps(profiled.Groups[0])
                == "A1=Y8B0000-0, A1A=G773666-1, A2=A788899-C, A3=F444777-3, A3A=G000444-5",
            "Every world and satellite gets a UWP; the main world keeps its own and caps the others' Population, a satellite's at one less again"
        );
        // The same worlds around a Tech Level 1 main world: A3 (Tech Level 3) rolls 7 for a
        // C starport, A3A (Tech Level 5) rolls 14 and keeps its spaceport, and A1A (Tech Level
        // 1) doesn't roll.
        var lowTech = WorldPlacement.AddProfiles(
            sizedFewMoons with
            {
                Groups =
                [
                    sizedFewMoons.Groups[0] with
                    {
                        Worlds =
                        [
                            .. sizedFewMoons
                                .Groups[0]
                                .Worlds.Select(world =>
                                    world.IsMainWorld ? world with { Uwp = "C788899-1" } : world
                                ),
                        ],
                    },
                ],
            },
            Dice([
                .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1 },
                .. new[] { 3, 3, 3, 3, 6, 6, 6, 6, 3, 3, 3, 3, 3, 1, 2, 3 },
                .. new[] { 1, 1, 1, 1, 5, 5, 3, 3, 3, 3, 1, 1, 6, 6 },
            ])
        );
        Check(
            Uwps(lowTech.Groups[0])
                == "A1=Y8B0000-0, A1A=G773666-1, A2=C788899-1, A3=C444777-3, A3A=G000444-5",
            "The starport roll uses the main world's Tech Level from its UWP"
        );
        // A to E is a starport. F, G and H are spaceports, and X and Y are none.
        Check(
            "ABCDE".All(port =>
                new PlacedWorld(WorldType.Hospitable, 3, 1) { Uwp = $"{port}669658-6" }.HasStarport
            )
                && "FGHXY".All(port =>
                    !new PlacedWorld(WorldType.Hospitable, 3, 1)
                    {
                        Uwp = $"{port}669658-6",
                    }.HasStarport
                )
                && !new PlacedWorld(WorldType.LargeGasGiant, 3, 1).HasStarport
                && lowTech
                    .Groups[0]
                    .Worlds.Where(world => world.HasStarport)
                    .Select(world => world.Name)
                    .SequenceEqual(["A2", "A3"]),
            "Which worlds have a starport"
        );
        Check(
            Uwps(
                    WorldPlacement
                        .AddProfiles(sizedMoons, Dice(Enumerable.Repeat(3, 80).ToArray()))
                        .Groups[0]
                )
                .Split(", ")
                .Select(entry => entry.Split('=')[1].Length)
                .SequenceEqual([9, 9, 9, 1, 9, 9, 9]),
            "A gas giant has no UWP"
        );

        // A satellite main world takes its place among its world's other satellites, and its
        // orbit is rolled first. A far one (Sa) rolls among the far orbits of the inclusion
        // zone: its Size R gas giant is in orbit 5 of a G5 IV star, so the zone ends at orbit
        // 22, and (1,3) is the third of orbits 14 to 22. The gas giant's own satellites, both
        // Size 2 or less, roll 15 and 7 of orbits 1 to 22.
        var moonAmongMoons = WithMoons(
            Placed(
                World("G5 IV", pbg: "002", w: "3", remarks: "Sa"),
                [1, 1, 1],
                [3, 3, 4, 4, 5, 5]
            ),
            [],
            [1, 3, 3, 2, 3, 3, 5, 2, 1, 2, 6, 4, 2],
            [1, 1, 1, 1, 1, 1]
        );
        Check(
            Worlds(moonAmongMoons.Groups[0]) == "5:LargeGasGiant^, 5:MainWorld*, 10:LargeGasGiant"
                && Moons(moonAmongMoons.Groups[0])
                    == "A1A:RadWorld:Close, A1B:InnerWorld:Far, A1C:MainWorld*:Far, A2A:IceWorld:Far",
            "A far satellite main world is lettered by its place among the other satellites"
        );
        // A Size T gas giant in orbit 0 of an M0 V star has a zone that ends at orbit 13, with
        // no far orbits. The main world is far by its trade code, so it goes in orbit 14, the
        // first far one, outside the zone, and rolls nothing. The gas giant's own satellites
        // roll 13 and 7 of orbits 1 to 13.
        var farOutsideZone = WithMoons(
            Placed(World("M0 V", pbg: "001", w: "2", remarks: "Sa"), [1, 1, 1], [4, 4]),
            [],
            [3, 2, 3, 1, 5, 2, 1],
            [1, 1, 1, 1]
        );
        Check(
            Worlds(farOutsideZone.Groups[0]) == "0:LargeGasGiant^, 0:MainWorld*"
                && Moons(farOutsideZone.Groups[0])
                    == "A1A:RadWorld:Close, A1B:InnerWorld:Close, A1C:MainWorld*:Far"
                && Distances(WorldPlacement.FitSatellites(farOutsideZone).Groups[0])
                    == "A1A=7:720 MM, A1B=13:5,400 MM, A1C=14:6,300 MM",
            "A far satellite main world is in the first far orbit when the inclusion zone has none"
        );
        // The inclusion zone (the GM's rule): a satellite is no further from its world than a
        // fifth of the gap between the world's orbit and the next orbit in (of its distance
        // from the star in orbit 0). The arguments are the world's orbit and its Size.
        Check(
            Math.Round(WorldPlacement.SatelliteZoneKm(0)) == 5_983_915
                && Math.Round(WorldPlacement.SatelliteZoneKm(1)) == 5_983_915
                && Math.Round(WorldPlacement.SatelliteZoneKm(3)) == 8_975_872
                && Math.Round(WorldPlacement.SatelliteZoneKm(5)) == 35_903_489,
            "The inclusion zone is a fifth of the gap to the next orbit in"
        );
        Check(
            WorldPlacement.LastSatelliteOrbit(3, 8) == 26
                && WorldPlacement.LastSatelliteOrbit(0, 8) == 24
                && WorldPlacement.LastSatelliteOrbit(0, 19) == 20
                && WorldPlacement.LastSatelliteOrbit(0, 0) == 26
                && WorldPlacement.LastSatelliteOrbit(0, 25) == 15
                && WorldPlacement.LastSatelliteOrbit(0, 27) == 13
                && WorldPlacement.LastSatelliteOrbit(0, 31) == 9
                && WorldPlacement.LastSatelliteOrbit(1, 31) == 9
                && WorldPlacement.LastSatelliteOrbit(3, 25) == 16
                && WorldPlacement.LastSatelliteOrbit(4, 31) == 14
                && WorldPlacement.LastSatelliteOrbit(5, 24) == 22
                && WorldPlacement.LastSatelliteOrbit(6, 25) == 26
                && WorldPlacement.LastSatelliteOrbit(6, 31) == 19
                && WorldPlacement.LastSatelliteOrbit(7, 31) == 22
                && WorldPlacement.LastSatelliteOrbit(8, 31) == 26
                && WorldPlacement.LastSatelliteOrbit(0, null) == 26,
            "The last satellite orbit in a world's inclusion zone"
        );
        // The first three orbits are for rings and for satellites of Size 2 or less.
        Check(
            WorldPlacement.FirstSatelliteOrbit(0) == 1
                && WorldPlacement.FirstSatelliteOrbit(2) == 1
                && WorldPlacement.FirstSatelliteOrbit(3) == 4
                && WorldPlacement.FirstSatelliteOrbit(10) == 4
                && WorldPlacement.FirstSatelliteOrbit(null) == 1,
            "A satellite over Size 2 starts at the fourth orbit"
        );
        // A Size R gas giant in orbit 0 has orbits 1 to 15, and five satellites. The first is
        // Size 2 and rolls 1 of orbits 1 to 15. The second is Size 6, so it rolls among orbits 4
        // to 15, and rolls the twelfth, 15. The third, Size 6, rolls 15 again and moves in to
        // 14, because 16 is outside the zone. The fourth, Size 2, rolls 31, above the two
        // rounds of 15, and again for 16, which is 1 again, so it moves out to 2. The fifth,
        // Size 6, rolls 15 again and moves in to 13. Orbits 14 and 15 are far.
        var tightZone = WithMoons(
            Placed(World("G2 V", pbg: "001", w: "2"), [1, 1, 1], [3, 3, 1, 1]),
            [],
            [6, 2, 1, 1, 2, 2, 6, 2, 2, 6, 2, 6, 1, 3, 4, 2, 4, 6, 1],
            [1, 3, 4, 4, 4, 4, 1, 3, 4, 4]
        );
        Check(
            Worlds(tightZone.Groups[0]) == "0:LargeGasGiant, 3:MainWorld*"
                && Moons(tightZone.Groups[0])
                    == "A1A:InnerWorld:Close, A1B:InnerWorld:Close, A1C:InnerWorld:Close, A1D:InnerWorld:Far, A1E:InnerWorld:Far"
                && Sizes(WorldPlacement.FitSatellites(tightZone).Groups[0])
                    == "A1=R, A1A=2, A1B=2, A1C=6, A1D=6, A1E=6, A2=7"
                && Distances(WorldPlacement.FitSatellites(tightZone).Groups[0])
                    == "A1A=1:70 MM, A1B=2:140 MM, A1C=13:4,200 MM, A1D=14:4,900 MM, A1E=15:5,600 MM",
            "Satellites roll among the orbits of the inclusion zone and stay inside it, and those over Size 2 stay out of the first three"
        );
        // A Size X gas giant in orbit 0 has the smallest zone there is, orbits 1 to 9, so 4 to
        // 9 for a satellite over Size 2. Five of those all roll orbit 4, and each moves out to
        // the next free orbit: there is room for them all.
        var smallestZone = WithMoons(
            Placed(World("G2 V", pbg: "001", w: "2"), [1, 1, 1], [6, 6, 1, 1]),
            [],
            [6, 2, 1, 1, 2, 1, 1, 2, 1, 1, 2, 1, 1, 2, 1, 1, 1],
            [4, 4, 4, 4, 4, 4, 4, 4, 4, 4]
        );
        Check(
            Worlds(smallestZone.Groups[0]) == "0:LargeGasGiant, 3:MainWorld*"
                && Sizes(smallestZone.Groups[0]) == "A1=X, A1A=6, A1B=6, A1C=6, A1D=6, A1E=6, A2=7"
                && Distances(smallestZone.Groups[0])
                    == "A1A=4:?, A1B=5:?, A1C=6:?, A1D=7:?, A1E=8:?",
            "The smallest inclusion zone has room for five satellites over Size 2"
        );
        // The same Size R gas giant in orbit 6 has all 26 orbits. A Size 2 satellite rolls 1.
        // A Size 6 one rolls (3,4), the sixteenth of orbits 4 to 26: 19. The next, Size 6,
        // rolls 34, above 23, and again for the tenth: 13. A Size 2 one rolls 27, above 26,
        // and again for 14. The last rolls 3. Orbits 14 and 19 are far.
        var wideZone = WithMoons(
            Placed(World("G2 V", pbg: "001", w: "2"), [1, 1, 1], [3, 3, 4, 4]),
            [],
            [1, 6, 2, 1, 1, 2, 3, 4, 2, 6, 4, 2, 4, 2, 5, 3, 3, 2, 2, 1, 3],
            [1, 3, 4, 4, 4, 4, 1, 3, 1, 3]
        );
        Check(
            Worlds(wideZone.Groups[0]) == "3:MainWorld*, 6:LargeGasGiant"
                && Moons(wideZone.Groups[0])
                    == "A2A:IceWorld:Close, A2B:IceWorld:Close, A2C:IceWorld:Close, A2D:IceWorld:Far, A2E:IceWorld:Far"
                && Sizes(wideZone.Groups[0]) == "A1=7, A2=R, A2A=2, A2B=2, A2C=6, A2D=2, A2E=6"
                && Distances(wideZone.Groups[0])
                    == "A2A=1:?, A2B=3:?, A2C=13:?, A2D=14:?, A2E=19:?",
            "A satellite is close in orbits 1 to 13 and far in orbits 14 to 26"
        );
        // Rings are in the first orbits, one to an orbit and no further out than the third, and
        // a satellite among them is a shepherd. The gas giant has two rings and Size 2
        // satellites in orbits 1, 2 and 3: the first two are shepherds.
        var shepherds = WithMoons(
            Placed(World("G2 V", pbg: "001", w: "2"), [1, 1, 1], [3, 3, 4, 4]),
            [],
            [1, 1, 1, 4, 2, 1, 1, 2, 1, 2, 2, 1, 3],
            [1, 3, 1, 3, 1, 3]
        );
        static string Shepherds(StarOrbitData system) =>
            string.Join(
                ", ",
                system.Groups[0].Worlds.Where(world => world.IsShepherd).Select(world => world.Name)
            );
        Check(
            Rings(shepherds.Groups[0]) == "A2:2"
                && Distances(shepherds.Groups[0]) == "A2A=1:?, A2B=2:?, A2C=3:?"
                && Shepherds(shepherds) == "A2A, A2B"
                && Shepherds(tightZone) == ""
                && Shepherds(moons) == "",
            "A satellite in one of the first three orbits is a shepherd when its world's rings reach that orbit"
        );
        // A close satellite main world (Lk) rolls among the close orbits of the zone: it is
        // Size 7, so orbits 4 to 13, and (1,4) is the fourth, orbit 7. The Big World's own
        // satellite, an Inferno, rolls 7 as well (of orbits 4 to 25) and moves out to 8.
        static StarOrbitData Locked(string uwp, int[] sizeDice, params int[] moonDice) =>
            WithMoons(
                Placed(
                    World("G2 V", pbg: "000", w: "3", remarks: "Lk", uwp: uwp),
                    [1, 1, 1],
                    [6, 6],
                    [4]
                ),
                sizeDice,
                moonDice,
                [6]
            );
        var lockedAmongMoons = Locked("A788899-C", [1, 1, 2, 2], 1, 4, 5, 1, 1, 4, 1);
        Check(
            Moons(lockedAmongMoons.Groups[0]) == "A1A:MainWorld*:Close, A1B:Inferno:Close",
            "A close satellite main world (Lk) is in the close band"
        );
        // A satellite main world keeps the Size of its UWP, and the world it orbits is larger:
        // made one larger than the main world when it rolls smaller. When it rolls the same
        // Size and the main world is its first satellite, the two are a double planet.
        var sizedLocked = WorldPlacement.FitSatellites(lockedAmongMoons);
        Check(
            Sizes(sizedLocked.Groups[0]) == "A1=9, A1A=7, A1B=8, A2=2"
                && Moons(sizedLocked.Groups[0]) == "A1A:MainWorld*:Close, A1B:Inferno:Close",
            "A Big World larger than the main world keeps its Size"
        );
        static string LockedSizes(int[] sizeDice, params int[] moonDice) =>
            Sizes(WorldPlacement.FitSatellites(Locked("AA88899-C", sizeDice, moonDice)).Groups[0]);
        Check(
            LockedSizes([1, 1, 2, 2], 1, 4, 5, 1, 1, 4, 1) == "A1=B, A1A=A, A1B=A, A2=2"
                && LockedSizes([1, 2, 2, 2], 1, 4, 5, 1, 1, 4, 1)
                    == "A1=A, A1A=A double, A1B=9, A2=2",
            "A Big World that rolls smaller than the main world is made one larger; one that rolls the same is its double"
        );
        // The main world rolls orbit 8 and the Inferno 7, so the main world is second.
        Check(
            Moons(Locked("AA88899-C", [1, 1, 2, 2], 1, 5, 5, 1, 1, 4, 1).Groups[0])
                == "A1A:Inferno:Close, A1B:MainWorld*:Close"
                && LockedSizes([1, 1, 2, 2], 1, 5, 5, 1, 1, 4, 1) == "A1=B, A1A=A, A1B=A, A2=2"
                && LockedSizes([1, 2, 2, 2], 1, 5, 5, 1, 1, 4, 1) == "A1=B, A1A=A, A1B=A, A2=2",
            "When the main world is not the first satellite, its world is always larger than it"
        );
        // Two Infernos around a main world of unknown Size: they may be in any orbit from the
        // fourth, keep the Sizes they rolled, and are Inner Worlds, as Infernos can't orbit the
        // main world.
        var unknownSize = WorldPlacement.FitSatellites(
            WithMoons(
                Placed(World("G2 V", pbg: "000", w: "1", uwp: "??88899-C"), [1, 1, 1], []),
                [],
                [6, 1, 1, 4, 1, 1, 3],
                [1, 4]
            )
        );
        Check(
            Sizes(unknownSize.Groups[0]) == "A1=?, A1A=A, A1B=7"
                && Moons(unknownSize.Groups[0]) == "A1A:InnerWorld:Close, A1B:InnerWorld:Close",
            "An unknown main world Size leaves its satellites as rolled"
        );
        Check(
            WithMoons(belt, [], [], []).Groups[0].Worlds.Count == 2
                && Sizes(WorldPlacement.FitSatellites(belt).Groups[0]) == "A1=0, A2=0",
            "Belts have no satellites or rings, and are Size 0"
        );
        // A satellite's orbit around its world has a name: Ay to Em close in, En to Zee far out.
        Check(
            string.Join(
                ", ",
                moonAmongMoons
                    .Groups[0]
                    .Worlds.Where(world => world.IsSatellite)
                    .Select(world => world.SatelliteOrbit)
            ) == "Gee, Oh, Pee, Tee"
                && moonAmongMoons
                    .Groups[0]
                    .Worlds.Where(world => !world.IsSatellite)
                    .All(world => world.SatelliteOrbit is null),
            "Satellite orbits have the names of the T5 table"
        );
        // A satellite's orbit has a number, 1 (Ay) to 26 (Zee), and a multiplier. Its distance
        // from the centre of its world is the multiplier times the world's diameter in
        // thousands of miles, as thousands of km. A world's diameter is its Size and a gas
        // giant's is in the gas giant table.
        Check(
            Enumerable
                .Range(1, 26)
                .Select(WorldPlacement.SatelliteOrbitMultiplier)
                .SequenceEqual([
                    1,
                    2,
                    3,
                    4,
                    5,
                    6,
                    8,
                    10,
                    20,
                    30,
                    40,
                    50,
                    60,
                    70,
                    80,
                    100,
                    150,
                    200,
                    250,
                    300,
                    400,
                    500,
                    600,
                    700,
                    800,
                    1000,
                ]),
            "The multiplier of each satellite orbit"
        );
        Check(
            new[] { 1, 8, 10, 19 }.All(size => WorldPlacement.DiameterThousandMiles(size) == size)
                && Enumerable
                    .Range(20, 13)
                    .Select(WorldPlacement.DiameterThousandMiles)
                    .SequenceEqual([20, 30, 40, 50, 60, 70, 80, 90, 125, 180, 220, 250, 250])
                && WorldPlacement.DiameterThousandMiles(0) == 0.5,
            "A world's diameter is its Size in thousands of miles, a gas giant's comes from the gas giant table, and Size 0 counts as half a thousand"
        );
        // The two examples with the tables: Luna in orbit Ell (12) of a Size 8 world, and
        // Titan in orbit Eye (9) of a Size R gas giant.
        Check(
            WorldPlacement.SatelliteDistanceKm(12, 8) == 400_000
                && WorldPlacement.SatelliteDistanceKm(9, 25) == 1_400_000
                && WorldPlacement.SatelliteDistanceKm(1, 1) == 1_000
                && WorldPlacement.SatelliteDistanceKm(26, 31) == 250_000_000
                && WorldPlacement.SatelliteDistanceKm(1, 0) == 500,
            "A satellite's distance is its orbit's multiplier times its world's diameter"
        );
        Check(
            WorldPlacement.SatelliteDistanceText(400_000) == "400 MM"
                && WorldPlacement.SatelliteDistanceText(500) == "1 MM"
                && WorldPlacement.SatelliteDistanceText(16_400) == "16 MM"
                && WorldPlacement.SatelliteDistanceText(999_000) == "999 MM"
                && WorldPlacement.SatelliteDistanceText(999_600) == "1,000 MM"
                && WorldPlacement.SatelliteDistanceText(1_000_000) == "1,000 MM"
                && WorldPlacement.SatelliteDistanceText(1_400_000) == "1,400 MM"
                && WorldPlacement.SatelliteDistanceText(30_000_000) == "30,000 MM"
                && WorldPlacement.SatelliteDistanceText(250_000_000) == "250,000 MM"
                && WorldPlacement.SatelliteDistanceText(1_250_000_000) == "1,250,000 MM",
            "A satellite's distance is in whole megametres, however far"
        );
        Check(
            StarOrbits.DistanceText(0.2) == "0.2 AU"
                && StarOrbits.DistanceText(1) == "1.0 AU"
                && StarOrbits.DistanceText(5.2) == "5.2 AU"
                && StarOrbits.DistanceText(10) == "10 AU"
                && StarOrbits.DistanceText(77) == "77 AU"
                && StarOrbits.DistanceText(39500) == "39,500 AU",
            "A distance in AU has one decimal place under 10 AU"
        );
        // The satellites of two gas giants, Size R (70 thousand miles) and Size T (90): orbits
        // Gee (7, times 8), Oh (15, times 80), Pee (16, times 100) and Tee (20, times 300).
        // The distance is set when the satellite is fitted to its world, so there is none
        // before that.
        Check(
            Distances(moonAmongMoons.Groups[0]) == "A1A=7:?, A1B=15:?, A1C=16:?, A2A=20:?"
                && Distances(WorldPlacement.FitSatellites(moonAmongMoons).Groups[0])
                    == "A1A=7:560 MM, A1B=15:5,600 MM, A1C=16:7,000 MM, A2A=20:27,000 MM"
                && moonAmongMoons
                    .Groups[0]
                    .Worlds.Where(world => !world.IsSatellite)
                    .All(world =>
                        world.SatelliteOrbitNumber is null && world.SatelliteDistanceKm is null
                    ),
            "Satellites are numbered outwards and are a distance from their world, a satellite main world too"
        );
        // A Size 9 Big World with the main world in orbit Gee (7, times 8) and an Inferno moved
        // out to Aitch (8, times 10); and the satellites of a main world of unknown Size.
        Check(
            Distances(sizedLocked.Groups[0]) == "A1A=7:72 MM, A1B=8:90 MM"
                && Distances(unknownSize.Groups[0]) == "A1A=6:?, A1B=7:?",
            "A satellite of a main world of unknown Size has no distance"
        );

        // Rotation: the first world of each kind goes to the Primary, the second to the Close
        // star, the third to the Near star, and round again. The Close star is in orbit 5 (its
        // own orbits 0 to 2) and the Near star in orbit 9 (0 to 6); the Primary loses orbits 5
        // and 9.
        var three = Placed(
            World("G2 V M1 VI M3 V", pbg: "003", w: "7"),
            [6, 4, 1],
            [3, 3, 3, 4, 3, 3, 6, 6, 3, 3, 3, 4, 1, 1, 3, 4, 5, 5],
            [6, 1, 3]
        );
        Check(
            three.Groups.Select(group => group.Orbit).SequenceEqual(new int?[] { null, 5, 9 })
                && three
                    .Groups.Select(group => group.HabitableZone)
                    .SequenceEqual(new int?[] { 3, 0, 0 }),
            "Each star has its own habitable zone"
        );
        Check(
            Worlds(three.Groups[0]) == "3:MainWorld*, 6:LargeGasGiant, 10:IceWorld"
                && Worlds(three.Groups[1]) == "0:Inferno, 2:LargeGasGiant"
                && Worlds(three.Groups[2]) == "2:LargeGasGiant, 6:BigWorld",
            "Each kind of world rotates around the stars, starting with the Primary"
        );
        Check(
            Names(three.Groups[0]) == "A1, A2, A3"
                && Names(three.Groups[1]) == "B1, B2"
                && Names(three.Groups[2]) == "C1, C2",
            "Each star's worlds are numbered from 1"
        );
        Check(
            WorldPlacement
                .UsableOrbits(three.Groups[0], three.Groups)
                .SequenceEqual([0, 1, 2, 3, 4, 6, 7, 8, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19])
                && WorldPlacement
                    .UsableOrbits(three.Groups[1], three.Groups)
                    .SequenceEqual([0, 1, 2])
                && WorldPlacement
                    .UsableOrbits(three.Groups[2], three.Groups)
                    .SequenceEqual([0, 1, 2, 3, 4, 5, 6]),
            "The Primary has orbits out to 19, less those that hold a star; another star has orbits up to its own less 3"
        );

        // A satellite main world's gas giant or Big World is the first of its kind, so the next
        // one goes to the Close star. Without a satellite the first goes to the Primary.
        var moonTwoStars = Placed(
            World("G2 V M1 VI", pbg: "002", w: "3", remarks: "Sa"),
            [6, 1, 1],
            [3, 3, 3, 3, 3, 4]
        );
        Check(
            Worlds(moonTwoStars.Groups[0]) == "3:LargeGasGiant^, 3:MainWorld*"
                && Worlds(moonTwoStars.Groups[1]) == "2:LargeGasGiant",
            "The gas giant a satellite main world orbits counts as the first gas giant"
        );
        var planetTwoStars = Placed(
            World("G2 V M1 VI", pbg: "002", w: "3"),
            [6, 1, 1],
            [3, 3, 3, 4, 3, 3, 3, 4]
        );
        Check(
            Worlds(planetTwoStars.Groups[0]) == "3:MainWorld*, 6:LargeGasGiant"
                && Worlds(planetTwoStars.Groups[1]) == "2:LargeGasGiant",
            "Otherwise the first gas giant goes to the Primary and the second to the Close star"
        );
        var lockedTwoStars = Placed(
            World("G2 V M1 VI", pbg: "000", w: "3", remarks: "Lk"),
            [6, 1, 1],
            [6, 6],
            [4]
        );
        Check(
            Worlds(lockedTwoStars.Groups[0]) == "3:BigWorld^, 3:MainWorld*"
                && Worlds(lockedTwoStars.Groups[1]) == "2:IceWorld"
                && Names(lockedTwoStars.Groups[0]) == "A1, A1A"
                && Names(lockedTwoStars.Groups[1]) == "B1",
            "The Big World a satellite main world orbits counts as the first other world"
        );

        // A star too close to the Primary has no orbits of its own and is passed over.
        var tight = Placed(
            World("G2 V M1 VI", pbg: "002", w: "3"),
            [3, 1, 1],
            [3, 3, 3, 3, 3, 3, 3, 3]
        );
        Check(
            tight.Groups[1].Orbit == 2
                && WorldPlacement.UsableOrbits(tight.Groups[1], tight.Groups).Count == 0
                && Worlds(tight.Groups[0]) == "3:MainWorld*, 4:LargeGasGiant, 5:LargeGasGiant"
                && tight.Groups[1].Worlds.Count == 0,
            "A star with no orbits of its own is passed over"
        );

        // HOUSE RULE: when the main world's orbit around the Primary holds another star, the
        // main world orbits that star, in that star's habitable zone. The Close star in orbit 3
        // has orbit 0 only, which is its habitable zone.
        var aroundClose = Placed(World("G2 V M1 VI"), [4, 1, 1], []);
        Check(
            aroundClose.Groups[1].Orbit == 3
                && aroundClose.Groups[0].Worlds.Count == 0
                && Worlds(aroundClose.Groups[1]) == "0:MainWorld*"
                && Names(aroundClose.Groups[1]) == "B1",
            "A main world whose orbit holds a star orbits that star, in its habitable zone"
        );
        var coldAroundPrimary = Placed(World("G2 V M1 VI", remarks: "Co"), [4, 1, 1], []);
        var coldAroundClose = Placed(World("G2 V M1 VI", remarks: "Co"), [5, 1, 1], []);
        Check(
            Worlds(coldAroundPrimary.Groups[0]) == "4:MainWorld*"
                && coldAroundPrimary.Groups[1].Worlds.Count == 0
                && coldAroundClose.Groups[0].Worlds.Count == 0
                && Worlds(coldAroundClose.Groups[1]) == "1:MainWorld*",
            "The orbit checked is the main world's own, moved by its climate, and the climate moves it around the other star too"
        );
        var moonAroundClose = Placed(
            World("G2 V M1 VI", pbg: "002", w: "3", remarks: "Sa"),
            [4, 1, 1],
            [3, 3, 3, 3, 3, 4]
        );
        Check(
            Worlds(moonAroundClose.Groups[1]) == "0:LargeGasGiant^, 0:MainWorld*"
                && Worlds(moonAroundClose.Groups[0]) == "5:LargeGasGiant",
            "A satellite main world goes to the star with its gas giant, and the next gas giant goes to the star after it"
        );
        var hotNoOrbits = Placed(World("G2 V M1 VI", remarks: "Ho"), [3, 1, 1], []);
        Check(
            hotNoOrbits.Groups[1].Orbit == 2
                && Worlds(hotNoOrbits.Groups[0]) == "3:MainWorld*"
                && hotNoOrbits.Groups[1].Worlds.Count == 0,
            "A star with no orbits of its own can't take the main world, which stays with the Primary"
        );
        var beltStays = Placed(World("G2 V M1 VI", uwp: "A000899-C"), [4, 1, 1], [3, 3]);
        Check(
            Worlds(beltStays.Groups[0]) == "6:AsteroidBelt*"
                && beltStays.Groups[1].Worlds.Count == 0,
            "A belt main world is placed as a belt, whatever star is in the habitable zone orbit"
        );

        // Precluded orbits: a large star's surface reaches an orbit, and its first orbit is the
        // next one out.
        Check(
            Surface("A0 IA") == 4
                && Surface("F5 IA") == 4
                && Surface("G0 IA") == 5
                && Surface("G5 IA") == 6
                && Surface("K0 IA") == 6
                && Surface("K5 IA") == 7
                && Surface("M0 IA") == 8
                && Surface("M5 IA") == 9
                && Surface("M9 IA") == 9,
            "The surface orbits of size Ia"
        );
        Check(
            Surface("A0 IB") == 1
                && Surface("A5 IB") == 2
                && Surface("G0 IB") == 2
                && Surface("G5 IB") == 4
                && Surface("K0 IB") == 5
                && Surface("K5 IB") == 6
                && Surface("M0 IB") == 7
                && Surface("M5 IB") == 8
                && Surface("M9 IB") == 8,
            "The surface orbits of size Ib"
        );
        Check(
            Surface("A0 II") == 0
                && Surface("F5 II") == 0
                && Surface("G0 II") == 1
                && Surface("G5 II") == 1
                && Surface("K0 II") == 2
                && Surface("K5 II") == 4
                && Surface("M0 II") == 5
                && Surface("M5 II") == 6
                && Surface("M9 II") == 7,
            "The surface orbits of size II"
        );
        Check(
            Surface("A0 III") == 0
                && Surface("K0 III") == 0
                && Surface("K5 III") == 1
                && Surface("M0 III") == 2
                && Surface("M5 III") == 5
                && Surface("M9 III") == 6,
            "The surface orbits of size III"
        );
        Check(
            Surface("F8 IA") == 4
                && Surface("G2 IB") == 2
                && Surface("K2 II") == 2
                && Surface("M7 III") == 5
                && Surface("B5 IA") == 4
                && Surface("O5 III") == 0
                && Surface("M2 IAB") == 7
                && Surface("M2 I") == 7,
            "A type between two entries uses the earlier one, O and B the first, Iab and I the Ib column"
        );
        Check(
            Surface("M5 IV") is null
                && Surface("G2 V") is null
                && Surface("M5 VI") is null
                && Surface("D") is null
                && Surface("M2 D") is null
                && Surface("BD") is null,
            "Smaller stars, white dwarfs and brown dwarfs engulf no orbits"
        );
        // HOUSE RULE: a binary pair with a giant has its preclusion zone 2 orbits further out.
        var giantBinary = Placed(World("K9 II M6 II"), [1, 1, 1], []).Groups[0];
        var giantBinarySurface = Math.Max(Surface("K9 II") ?? -1, Surface("M6 II") ?? -1);
        Check(
            giantBinary.Stars.Count == 2
                && giantBinarySurface >= 0
                && WorldPlacement.PrecludedOrbit(giantBinary) == giantBinarySurface + 2
                && WorldPlacement.UsableOrbits(giantBinary, [giantBinary])[0]
                    == giantBinarySurface + 3,
            "A binary giant Primary (K9 II M6 II) is precluded 2 orbits past its larger star's surface"
        );
        Check(
            WorldPlacement.PrecludedOrbit(giantBinary with { Slot = StarSlot.Near, Orbit = 14 })
                == giantBinarySurface + 2,
            "So is a binary giant pair in any other group"
        );
        Check(
            WorldPlacement.PrecludedOrbit(Placed(World("M5 III"), [1, 1, 1], []).Groups[0]) == 5
                && WorldPlacement.PrecludedOrbit(
                    Placed(World("M1 V M1 V"), [1, 1, 1], []).Groups[0]
                )
                    is null
                && WorldPlacement.BinaryGiantPreclusionOrbits == 2,
            "A single giant is precluded to its surface, and a pair of small stars not at all"
        );
        var giant = Placed(World("K2 III", pbg: "000", w: "3"), [1, 1, 1], [3, 4, 1, 1], [1, 2]);
        Check(
            giant.Groups[0].HabitableZone == 8
                && WorldPlacement.UsableOrbits(giant.Groups[0], giant.Groups)[0] == 1
                && Worlds(giant.Groups[0]) == "1:Inferno, 8:MainWorld*, 17:IceWorld",
            "A K2 III star's surface is at orbit 0, so its first orbit is 1"
        );
        Check(
            WorldPlacement
                .UsableOrbits(Placed(World("M5 III"), [1, 1, 1], []).Groups[0], [])
                .SequenceEqual(Enumerable.Range(6, 14))
                && WorldPlacement
                    .UsableOrbits(Placed(World("M5 IA"), [1, 1, 1], []).Groups[0], [])
                    .SequenceEqual(Enumerable.Range(10, 10))
                && WorldPlacement.UsableOrbits(Placed(World("K2 IV"), [1, 1, 1], []).Groups[0], [])[
                    0
                ] == 0,
            "An M5 III star's first orbit is 6, an M5 Ia star's is 10 and a subgiant's is 0"
        );
        // A large star that is not the Primary loses its inner orbits too: an M0 III star in
        // Near orbit 9 has orbits 3 to 6.
        var farGiant = Placed(World("M0 II M0 III"), [1, 4, 1], []);
        Check(
            farGiant.Groups[1] is { Slot: StarSlot.Near, Orbit: 9 }
                && WorldPlacement
                    .UsableOrbits(farGiant.Groups[1], farGiant.Groups)
                    .SequenceEqual([3, 4, 5, 6]),
            "A large star away from the Primary has orbits from its surface to its own orbit less 3"
        );

        // Counts the data doesn't give.
        var noW = Placed(
            World("G2 V", pbg: "000", w: ""),
            [1, 1, 1],
            [3, 4, 4, 4, 6, 6],
            [1, 1, 1],
            [1, 2]
        );
        Check(
            noW.OtherWorldsRolled
                && Worlds(noW.Groups[0]) == "0:Inferno, 1:Inferno, 3:MainWorld*, 7:Worldlet",
            "With no W the number of other worlds is rolled on 2D"
        );
        var noPbg = Placed(
            World("G2 V", pbg: "???", w: "5"),
            [1, 1, 1],
            [3, 4, 6, 6],
            [1, 1],
            [1, 1]
        );
        Check(
            noPbg is { OtherWorldsRolled: true, GasGiantsUnknown: true, BeltsUnknown: true }
                && Worlds(noPbg.Groups[0]) == "0:Inferno, 3:MainWorld*, 7:Worldlet",
            "With no PBG no gas giants or belts are placed"
        );

        // More worlds than orbits: the rest are counted as unplaced.
        var threes = () => 3;
        var full = WorldPlacement.Place(
            StarOrbits.Place(SystemDataLookup.ParseStars("G2 V").Stars, Dice(1, 1, 1)),
            SystemDataLookup.Describe(World("G2 V", pbg: "00Z", w: "34")),
            threes,
            threes,
            threes
        );
        Check(
            full.Groups[0].Worlds.Count == 20
                && full.UnplacedWorlds == 14
                && full.Groups[0]
                    .Worlds.Select(world => world.Orbit)
                    .SequenceEqual(Enumerable.Range(0, 20)),
            "When every orbit is taken the excess worlds are ignored, and counted"
        );

        // Unknown stellar data places nothing, and placing worlds leaves the stars where they were.
        Check(
            WorldPlacement.Describe(World("")) is { Known: false, Groups.Count: 0 },
            "Unknown stellar data places no worlds"
        );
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
        var reginaSystem = WorldPlacement.Describe(regina);
        Check(
            reginaSystem
                .Groups.Select(group => (group.Name, group.Slot, group.Orbit))
                .SequenceEqual(
                    StarOrbits
                        .Describe(regina)
                        .Groups.Select(group => (group.Name, group.Slot, group.Orbit))
                ),
            "Placing worlds does not move the stars"
        );

        // Pinned systems. The dice were worked out separately in Node and the placement by hand,
        // so these must not be edited to make a change pass (they were worked out again when the
        // rotation and precluded orbits followed the T5 text). Regina is a satellite; its F7 V
        // Primary has its habitable zone in orbit 4, which holds the brown dwarf, so by the GM's
        // house rule Regina and the gas giant it orbits go to the brown dwarf, in its habitable
        // zone (orbit 0). The next gas giant goes to the M3 V star and the third to the Primary.
        // That gas giant has two other satellites closer in, so Regina is B1C. Regina's values
        // were pinned again from the generator when that house rule came in.
        Check(
            reginaSystem
                .Groups.Select(group => group.HabitableZone)
                .SequenceEqual(new int?[] { 4, 0, 0 })
                && Worlds(reginaSystem.Groups[0]) == "0:BigWorld, 3:BigWorld, 5:LargeGasGiant"
                && Worlds(reginaSystem.Groups[1]) == "0:LargeGasGiant^, 0:MainWorld*, 1:RadWorld"
                && Worlds(reginaSystem.Groups[2]) == "0:LargeGasGiant, 6:IceWorld, 7:IceWorld"
                && reginaSystem is { OtherWorldsRolled: false, UnplacedWorlds: 0 },
            "Regina's worlds are pinned"
        );
        Check(
            Names(reginaSystem.Groups[0]) == "A1, A2, A3"
                && Names(reginaSystem.Groups[1]) == "B1, B1C, B2"
                && Names(reginaSystem.Groups[2]) == "C1, C2, C3"
                && reginaSystem.Groups[1].Worlds.Single(world => world.IsMainWorld)
                    is {
                        Name: "B1C",
                        IsSatellite: true,
                        Band: SatelliteBand.Far,
                        Orbit: 0,
                        DistanceAu: 0.2
                    },
            "Regina is B1C, a far satellite of the first world out from B"
        );
        // The satellites, sizes and UWPs were worked out separately too (in Node, from the
        // "satellites", "world-sizes" and "world-profiles" dice), the UWPs again when the GM's
        // satellite Population and starport rules came in, and all of them again when the GM's
        // inclusion zone replaced the close or far and Flux rolls, and again when satellites
        // over Size 2 were kept out of the first three orbits (the worlds are sized first, and
        // each satellite is sized as it is rolled).
        // The kinds are the ones left after each satellite is fitted to its world.
        Check(
            Moons(reginaSystem.Groups[0])
                == "A2A:InnerWorld:Close, A2B:BigWorld:Far, A3A:BigWorld:Close, A3B:Hospitable:Close, A3C:BigWorld:Close, A3D:Hospitable:Close, A3E:Inferno:Far"
                && Rings(reginaSystem.Groups[0]) == "A1:3"
                && Moons(reginaSystem.Groups[1])
                    == "B1A:RadWorld:Close, B1B:StormWorld:Close, B1C:MainWorld*:Far"
                && Rings(reginaSystem.Groups[1]) == ""
                && Moons(reginaSystem.Groups[2]) == "C1A:StormWorld:Close, C1B:BigWorld:Close"
                && Rings(reginaSystem.Groups[2]) == "C3:2"
                && reginaSystem.Groups.All(group => group.Worlds.All(world => !world.IsShepherd)),
            "Regina's satellites and rings are pinned"
        );
        Check(
            Sizes(reginaSystem.Groups[0])
                == "A1=G, A2=B, A2A=9, A2B=A, A3=R, A3A=F, A3B=5, A3C=C, A3D=7, A3E=8"
                && Sizes(reginaSystem.Groups[1]) == "B1=Q, B1A=A, B1B=8, B1C=7, B2=7"
                && Sizes(reginaSystem.Groups[2]) == "C1=R, C1A=A, C1B=D, C2=4, C3=6",
            "Regina's sizes are pinned"
        );
        Check(
            Distances(reginaSystem.Groups[0])
                == "A2A=6:66 MM, A2B=17:1,650 MM, A3A=7:560 MM, A3B=10:2,100 MM, A3C=11:2,800 MM, A3D=12:3,500 MM, A3E=20:21,000 MM"
                && Distances(reginaSystem.Groups[1])
                    == "B1A=9:1,200 MM, B1B=10:1,800 MM, B1C=15:4,800 MM"
                && Distances(reginaSystem.Groups[2]) == "C1A=4:280 MM, C1B=12:3,500 MM",
            "Regina's satellite orbits and distances are pinned"
        );
        Check(
            Uwps(reginaSystem.Groups[0])
                == "A1=YGC7442-8, A2=YBE8577-6, A2A=Y973355-8, A2B=YA88201-8, A3=-, A3A=YFF9303-A, A3B=Y599111-6, A3C=YCD9669-4, A3D=H764466-5, A3E=Y8B0000-0"
                && Uwps(reginaSystem.Groups[1])
                    == "B1=-, B1A=YA9A000-0, B1B=Y8D4000-0, B1C=A788899-C, B2=Y768000-0"
                && Uwps(reginaSystem.Groups[2])
                    == "C1=-, C1A=YAC7000-0, C1B=YDFA354-8, C2=Y476000-0, C3=Y640000-0",
            "Regina's UWPs are pinned"
        );
        var castorSystem = WorldPlacement.Describe(
            new SelectedWorld(
                "Castor",
                "Solomani Rim",
                "2339",
                "A0009AB-C",
                "520",
                "8",
                "A1 V M5 V A2 V M2 V M1 V M1 V",
                "As Hi In Na Va Pz Ht",
                "SoCf",
                null,
                "Solo"
            )
        );
        Check(
            castorSystem
                .Groups.Select(group => group.HabitableZone)
                .SequenceEqual(new int?[] { 7, 7, 0 })
                && Worlds(castorSystem.Groups[0])
                    == "0:InnerWorld, 3:RadWorld, 11:AsteroidBelt*, 13:AsteroidBelt"
                && Worlds(castorSystem.Groups[1]) == "1:InnerWorld, 6:Inferno, 7:AsteroidBelt"
                && Worlds(castorSystem.Groups[2]) == "0:Hospitable",
            "Castor's worlds are pinned"
        );
        Check(
            Names(castorSystem.Groups[0]) == "AB1, AB2, AB3, AB4"
                && Names(castorSystem.Groups[1]) == "CD1, CD2, CD3"
                && Names(castorSystem.Groups[2]) == "EF1",
            "Worlds around a binary pair are named with both stars' letters"
        );
        Check(
            Moons(castorSystem.Groups[0]) == ""
                && Moons(castorSystem.Groups[1]) == "CD1A:InnerWorld:Far, CD2A:StormWorld:Close"
                && Moons(castorSystem.Groups[2]) == ""
                && castorSystem.Groups.All(group => Rings(group) == ""),
            "Castor's satellites are pinned"
        );
        Check(
            Sizes(castorSystem.Groups[0]) == "AB1=3, AB2=A, AB3=0, AB4=0"
                && Sizes(castorSystem.Groups[1]) == "CD1=6, CD1A=2, CD2=B, CD2A=8, CD3=0"
                && Sizes(castorSystem.Groups[2]) == "EF1=7",
            "Castor's sizes are pinned"
        );
        Check(
            Distances(castorSystem.Groups[1]) == "CD1A=21:2,400 MM, CD2A=12:550 MM",
            "Castor's satellite distances are pinned"
        );
        Check(
            Uwps(castorSystem.Groups[0])
                == "AB1=Y330100-5, AB2=YAA6000-0, AB3=A0009AB-C, AB4=G000853-5"
                && Uwps(castorSystem.Groups[1])
                    == "CD1=Y677423-2, CD1A=Y230000-0, CD2=YBB0000-0, CD2A=Y870000-0, CD3=Y000400-6"
                && Uwps(castorSystem.Groups[2]) == "EF1=H785733-5",
            "Castor's UWPs are pinned"
        );
        // One entry for each world of W; a satellite main world and the world it orbits share
        // an orbit but are both worlds.
        Check(
            reginaSystem.Groups.Sum(group => Worlds(group).Split(", ").Length) == 9
                && castorSystem.Groups.Sum(group => Worlds(group).Split(", ").Length) == 8,
            "The worlds placed add up to W"
        );
        Check(
            Worlds(WorldPlacement.Describe(regina).Groups[2]) == Worlds(reginaSystem.Groups[2])
                && Moons(WorldPlacement.Describe(regina).Groups[1])
                    == Moons(reginaSystem.Groups[1]),
            "The same system gives the same worlds and satellites"
        );

        Console.WriteLine(
            "World placement: habitable zones, the placement chart, the main world as a planet, satellite and belt, a main world around the star in its orbit, rotation around the stars, taken and precluded orbits, names, climate codes, satellites and rings, the inclusion zone, the first orbits and shepherds, satellite orbits and distances, sizes, double planets and kinds, UWPs, satellite Populations, starports, rolled counts, excess worlds and pinned systems passed."
        );
    }
}
