namespace MTU.Core;

/// <summary>What a placed world is. The main world is MainWorld unless it is a belt, which is an
/// AsteroidBelt marked as the main world.</summary>
public enum WorldType
{
    MainWorld,
    LargeGasGiant,
    SmallGasGiant,
    IceGiant,
    AsteroidBelt,
    Inferno,
    InnerWorld,
    BigWorld,
    StormWorld,
    RadWorld,
    Hospitable,
    Worldlet,
    IceWorld,
}

/// <summary>Whether a satellite orbits its world closely or far out.</summary>
public enum SatelliteBand
{
    Close,
    Far,
}

/// <summary>A world in an orbit around one of the system's stars, <see cref="DistanceAu"/> AU
/// from it. A satellite has the orbit and distance of the world it orbits.</summary>
public sealed record PlacedWorld(WorldType Type, int Orbit, double DistanceAu)
{
    /// <summary>
    /// The name from its position: the letters of its star and its number out from the star
    /// ("A3", or "AB1" around a binary pair), with a letter added for a satellite ("A3A").
    /// </summary>
    public string Name { get; init; } = "";

    public bool IsMainWorld { get; init; }

    /// <summary>True for a satellite of the world listed before it, in the same orbit.</summary>
    public bool IsSatellite { get; init; }

    /// <summary>A satellite's orbit around its world: close or far. Null for a world.</summary>
    public SatelliteBand? Band { get; init; }

    /// <summary>The rings around a world.</summary>
    public int Rings { get; init; }

    /// <summary>The Size, as in a UWP: 0 to 19 for worlds and 20 and up for gas giants. Null for a
    /// main world whose UWP doesn't give it.</summary>
    public int? Size { get; init; }

    /// <summary>True for a satellite as large as the world it orbits: the two are a double
    /// planet.</summary>
    public bool IsDoublePlanet { get; init; }

    /// <summary>True for a satellite in one of the first three orbits of a world whose rings
    /// reach that orbit: a shepherd of the rings.</summary>
    public bool IsShepherd { get; init; }

    /// <summary>The UWP. The main world's is the one in the data; a gas giant has none.</summary>
    public string? Uwp { get; init; }

    /// <summary>True when the UWP has a starport (A to E), rather than a spaceport (F, G or H)
    /// or none (X or Y).</summary>
    public bool HasStarport =>
        Uwp is { Length: > 0 } uwp && char.ToUpperInvariant(uwp[0]) is >= 'A' and <= 'E';

    /// <summary>The name of a satellite's orbit around its world: Ay to Em for the close orbits
    /// and En to Zee for the far ones, counted outwards.</summary>
    public string? SatelliteOrbit { get; init; }

    /// <summary>The number of a satellite's orbit around its world, counted outwards: 1 for Ay
    /// to 26 for Zee. Null for a world.</summary>
    public int? SatelliteOrbitNumber { get; init; }

    /// <summary>How far a satellite is from the centre of the world it orbits, in km. Null for
    /// a world, and for a satellite of a main world whose UWP doesn't give its Size.</summary>
    public double? SatelliteDistanceKm { get; init; }

    /// <summary>True for the gas giant or Big World a satellite main world orbits.</summary>
    public bool HostsMainWorld { get; init; }

    /// <summary>The kind a satellite rolled, when fitting it to its world changed it to
    /// <see cref="Type"/>. Null when it is still what it rolled.</summary>
    public WorldType? RolledType { get; init; }

    /// <summary>The mass in Earth masses, set by <see cref="OrbitalPeriods"/>. Null for a belt
    /// and for a main world whose UWP doesn't give its Size.</summary>
    public double? EarthMasses { get; init; }

    /// <summary>How long one orbit takes, in days, set by <see cref="OrbitalPeriods"/>: a
    /// world's year around its star, or a satellite's orbit around its world. Null for a
    /// satellite with no distance or around a world with no mass.</summary>
    public double? PeriodDays { get; init; }

    /// <summary>What it is tidally locked to, set by <see cref="WorldRotation"/>.</summary>
    public TidalLock Lock { get; init; }

    /// <summary>The length of its day, in hours, set by <see cref="WorldRotation"/>: 0 for a
    /// world locked to its star, and the orbit period for a satellite locked to its world or a
    /// world locked to its satellite. Null for a belt, and for a locked satellite with no
    /// period.</summary>
    public double? DayHours { get; init; }
}

/// <summary>
/// Places a system's worlds in orbits around its stars: the main world, then the gas giants, the
/// belts and the other worlds. The method is T5's (habitable zone orbits, the Basic Placement
/// Chart and the orbits a star allows) around the stars placed by "Stars and Orbits.md";
/// ARCHITECTURE.md (World placement) has the detail and the assumptions.
/// </summary>
public static class WorldPlacement
{
    /// <summary>
    /// The <see cref="SeededRandom"/> labels: where worlds go, what the other worlds are, and how
    /// many other worlds there are when the data doesn't say. Each has its own sequence, so a
    /// change to one doesn't move the others. Changing a label, or the number or order of its
    /// rolls, changes every system.
    /// </summary>
    public const string OrbitSeedLabel = "world-orbits";
    public const string TypeSeedLabel = "world-types";
    public const string CountSeedLabel = "world-count";
    public const string SatelliteSeedLabel = "satellites";
    public const string SizeSeedLabel = "world-sizes";
    public const string ProfileSeedLabel = "world-profiles";
    public const string RotationSeedLabel = "rotation";

    private const string SizeCodes = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    // Rows O, B, A, F, G, K, M; columns Ia, Ib, II, III, IV, V, VI, D. -1 is a blank in the table.
    private const string SpectralRows = "OBAFGKM";
    private static readonly int[,] HabitableZones =
    {
        { 15, 15, 14, 13, 12, 11, -1, 1 },
        { 13, 13, 12, 11, 10, 9, -1, 0 },
        { 12, 11, 9, 7, 7, 7, -1, 0 },
        { 11, 10, 9, 6, 6, 4, 3, 0 },
        { 12, 10, 9, 7, 5, 3, 2, 0 },
        { 12, 10, 9, 8, 5, 2, 1, 0 },
        { 12, 11, 10, 9, -1, 0, 0, 0 },
    };
    private const int MainSequenceColumn = 5;
    private const int WhiteDwarfColumn = 7;

    /// <summary>The Primary may have worlds out to this orbit.</summary>
    public const int LastPrimaryOrbit = 19;

    // The orbit at the surface of a large star, as (spectral type and decimal, orbit): A5 is 25,
    // with O = 0, B = 10, A = 20, F = 30, G = 40, K = 50 and M = 60. A star uses the last entry
    // at or before its own type.
    private static readonly (int From, int Orbit)[] SurfaceIa =
    [
        (20, 4),
        (40, 5),
        (45, 6),
        (55, 7),
        (60, 8),
        (65, 9),
    ];
    private static readonly (int From, int Orbit)[] SurfaceIb =
    [
        (20, 1),
        (25, 2),
        (45, 4),
        (50, 5),
        (55, 6),
        (60, 7),
        (65, 8),
    ];
    private static readonly (int From, int Orbit)[] SurfaceII =
    [
        (20, 0),
        (40, 1),
        (50, 2),
        (55, 4),
        (60, 5),
        (65, 6),
        (69, 7),
    ];
    private static readonly (int From, int Orbit)[] SurfaceIII =
    [
        (20, 0),
        (55, 1),
        (60, 2),
        (65, 5),
        (69, 6),
    ];

    private static readonly int[] World1Orbits = [10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9];
    private static readonly WorldType[] InnerWorlds =
    [
        WorldType.Inferno,
        WorldType.InnerWorld,
        WorldType.BigWorld,
        WorldType.StormWorld,
        WorldType.RadWorld,
        WorldType.Hospitable,
    ];
    private static readonly WorldType[] OuterWorlds =
    [
        WorldType.Worldlet,
        WorldType.IceWorld,
        WorldType.BigWorld,
        WorldType.IceWorld,
        WorldType.RadWorld,
        WorldType.IceWorld,
    ];

    // The satellites of inner and habitable zone worlds are as the worlds there; an outer
    // satellite differs from an outer world on a roll of 4.
    private static readonly WorldType[] OuterSatellites =
    [
        WorldType.Worldlet,
        WorldType.IceWorld,
        WorldType.BigWorld,
        WorldType.StormWorld,
        WorldType.RadWorld,
        WorldType.IceWorld,
    ];

    // A satellite's orbit is one of 26 slots, counted outwards: 13 close and then 13 far.
    private const int SatelliteSlotsPerBand = 13;

    // The multiplier of each satellite orbit, Ay to Zee: a satellite is this many times its
    // world's diameter from it.
    private static readonly int[] SatelliteOrbitMultipliers =
    [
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
    ];

    // The diameters of gas giants in thousands of miles, from Size L (20) to Size Y (32).
    private const int SmallestGasGiantSize = 20;
    private static readonly int[] GasGiantDiameters =
    [
        20,
        30,
        40,
        50,
        60,
        70,
        80,
        90,
        125,
        180,
        220,
        250,
        250,
    ];

    public const double KmPerAu = 149_597_870.7;

    /// <summary>A world's satellites are within this share of the gap to the next orbit in.</summary>
    public const double SatelliteZoneShare = 0.2;
    private static readonly string[] SatelliteOrbits =
    [
        "Ay",
        "Bee",
        "Cee",
        "Dee",
        "Ee",
        "Eff",
        "Gee",
        "Aitch",
        "Eye",
        "Jay",
        "Kay",
        "Ell",
        "Em",
        "En",
        "Oh",
        "Pee",
        "Que",
        "Arr",
        "Ess",
        "Tee",
        "Yu",
        "Vee",
        "Dub",
        "Ex",
        "Wye",
        "Zee",
    ];

    /// <summary>The stars and worlds of a system. The same system always gets the same result:
    /// the dice are seeded from the sector abbreviation and hex.</summary>
    public static StarOrbitData Describe(SelectedWorld world)
    {
        var stars = StarOrbits.Describe(world);
        if (!stars.Known)
            return stars;
        SeededRandom Dice(string label) =>
            SeededRandom.ForSystem(world.SectorAbbreviation, world.Hex, label);
        var worlds = Place(
            stars,
            SystemDataLookup.Describe(world),
            Dice(OrbitSeedLabel).D6,
            Dice(TypeSeedLabel).D6,
            Dice(CountSeedLabel).D6
        );
        // The worlds are sized before they get satellites, because how far out a satellite may
        // be depends on how large its world is. The satellites' sizes follow from the same dice,
        // as each satellite is rolled.
        var sizes = Dice(SizeSeedLabel);
        var sized = FitSatellites(
            AddSatellites(AddWorldSizes(worlds, sizes.D6), Dice(SatelliteSeedLabel).D6, sizes.D6)
        );
        var periods = OrbitalPeriods.AddPeriods(AddProfiles(sized, Dice(ProfileSeedLabel).D6));
        return WorldRotation.AddDays(periods, Dice(RotationSeedLabel).D6);
    }

    /// <summary>
    /// Places the worlds around the stars already placed. <paramref name="orbitD6"/> rolls where
    /// worlds go (and whether a gas giant is large or small), <paramref name="typeD6"/> what each
    /// other world is, and <paramref name="countD6"/> how many other worlds there are when the
    /// data doesn't say.
    /// </summary>
    public static StarOrbitData Place(
        StarOrbitData stars,
        SystemData system,
        Func<int> orbitD6,
        Func<int> typeD6,
        Func<int> countD6
    )
    {
        if (!stars.Known || stars.Groups.Count == 0)
            return stars;
        int Roll2D(Func<int> d6) => d6() + d6();

        var hosts = stars.Groups.Select(group => new Host(group, stars.Groups)).ToList();
        var primary = hosts[0];
        var gasGiants = system.GasGiants ?? 0;
        var belts = system.AsteroidBelts ?? 0;
        var rolled = system.OtherWorlds is null;
        var otherWorlds = system.OtherWorlds ?? Roll2D(countD6);
        var unplaced = 0;
        var smallGasGiants = 0;
        // Whose turn it is. Each kind of world rotates around the stars, the first of them
        // going to the Primary.
        var turn = 0;

        (WorldType Type, int Size) GasGiant()
        {
            // 2D on the gas giant table gives the Size (2 is M, 12 is X). 2 or 3 is a small gas
            // giant, and every second small one is an ice giant of the same Size.
            var roll = Roll2D(orbitD6);
            var size = roll + 19;
            if (roll > 3)
                return (WorldType.LargeGasGiant, size);
            smallGasGiants++;
            return (smallGasGiants % 2 == 0 ? WorldType.IceGiant : WorldType.SmallGasGiant, size);
        }

        // Puts a world around the star whose turn it is, or the next one with a free orbit, in
        // the free orbit closest to the one asked for.
        Host? Put(Func<Host, int> target, Func<Host, int, PlacedWorld[]> worlds)
        {
            for (var step = 0; step < hosts.Count; step++)
            {
                var index = (turn + step) % hosts.Count;
                var host = hosts[index];
                if (host.Closest(target(host)) is not { } orbit)
                    continue;
                host.Take(orbit, worlds(host, orbit));
                turn = (index + 1) % hosts.Count;
                return host;
            }
            unplaced++;
            return null;
        }
        static PlacedWorld World(WorldType type, int orbit, int? size = null) =>
            new(type, orbit, StarOrbits.OrbitDistanceAu(orbit))
            {
                Size = type == WorldType.AsteroidBelt ? 0 : size,
            };

        // The main world is in the habitable zone, or as far from it as its climate puts it: an
        // orbit in for Hot or Tropic, one out for Cold or Tundra, two out for Frozen. A Twilight
        // Zone world is in orbit 0 or 1.
        int MainWorldOrbit(Host host)
        {
            var orbit = Math.Max(
                StarOrbits.FirstOrbit,
                host.HabitableZone + system.MainWorldOrbitOffset
            );
            return system.MainWorldInTwilightZone ? Math.Min(orbit, 1) : orbit;
        }

        // HOUSE RULE (the GM's): when the Primary's orbit for the main world holds another star,
        // the main world orbits that star instead, in that star's habitable zone (moved by its
        // climate in the same way). A belt main world is not moved.
        // RULES-ASSUMPTION: the orbit checked is the one the main world would take, so the
        // habitable zone orbit moved by its climate. A star with no free orbit of its own can't
        // take the main world, which then stays with the Primary in the closest free orbit.
        int MainWorldStar()
        {
            var orbit = MainWorldOrbit(primary);
            var index = hosts.FindIndex(host => host.Group.Orbit == orbit);
            return index > 0 && hosts[index].HasFreeOrbit ? index : 0;
        }

        // The main world orbits the Primary. When it is a satellite, the gas giant or Big World
        // it orbits is the first of its kind, so the next one goes to the next star.
        var hostType = (WorldType?)null;
        var hostSize = (int?)null;
        // The star after the one a satellite main world's gas giant or Big World went to.
        var afterHost = 1 % hosts.Count;
        if (system.MainWorldIsBelt)
        {
            // A belt main world is placed as a belt, without regard to the habitable zone.
            var roll = Roll2D(orbitD6);
            Put(
                host => host.HabitableZone + BeltOffset(roll),
                (_, orbit) =>
                    [
                        World(WorldType.AsteroidBelt, orbit) with
                        {
                            Uwp = system.MainWorldUwp,
                            IsMainWorld = true,
                        },
                    ]
            );
        }
        else if (system.MainWorldIsSatellite)
        {
            // Its host takes the main world's orbit: one of the gas giants, or a Big World that is
            // one of the other worlds (or an extra world when there are none).
            if (gasGiants > 0)
            {
                gasGiants--;
                (hostType, hostSize) = GasGiant();
            }
            else
            {
                otherWorlds = Math.Max(0, otherWorlds - 1);
                hostType = WorldType.BigWorld;
            }
            var band = system.MainWorldIsCloseSatellite ? SatelliteBand.Close : SatelliteBand.Far;
            turn = MainWorldStar();
            var placed = Put(
                MainWorldOrbit,
                (_, orbit) =>
                    [
                        World(hostType.Value, orbit, hostSize) with
                        {
                            HostsMainWorld = true,
                        },
                        World(WorldType.MainWorld, orbit, system.MainWorldSize) with
                        {
                            Uwp = system.MainWorldUwp,
                            IsMainWorld = true,
                            IsSatellite = true,
                            Band = band,
                        },
                    ]
            );
            if (placed is not null)
                afterHost = (hosts.IndexOf(placed) + 1) % hosts.Count;
        }
        else
        {
            turn = MainWorldStar();
            Put(
                MainWorldOrbit,
                (_, orbit) =>
                    [
                        World(WorldType.MainWorld, orbit, system.MainWorldSize) with
                        {
                            Uwp = system.MainWorldUwp,
                            IsMainWorld = true,
                        },
                    ]
            );
        }

        turn = hostType is null or WorldType.BigWorld ? 0 : afterHost;
        for (var index = 0; index < gasGiants; index++)
        {
            var (type, size) = GasGiant();
            var roll = Roll2D(orbitD6);
            Put(
                host => host.HabitableZone + GasGiantOffset(type, roll),
                (_, orbit) => [World(type, orbit, size)]
            );
        }
        turn = 0;
        for (var index = 0; index < belts; index++)
        {
            var roll = Roll2D(orbitD6);
            Put(
                host => host.HabitableZone + BeltOffset(roll),
                (_, orbit) => [World(WorldType.AsteroidBelt, orbit)]
            );
        }
        turn = hostType == WorldType.BigWorld ? afterHost : 0;
        for (var index = 0; index < otherWorlds; index++)
        {
            // The last world is placed with the World2 column, which is further out.
            var roll = Roll2D(orbitD6);
            var target = index == otherWorlds - 1 ? World2Orbit(roll) : World1Orbit(roll);
            var type = typeD6();
            Put(
                _ => target,
                (host, orbit) => [World(OtherWorldType(orbit, host.HabitableZone, type), orbit)]
            );
        }

        return stars with
        {
            Groups =
            [
                .. hosts.Select(host =>
                    host.Group with
                    {
                        HabitableZone = host.HabitableZone,
                        Worlds = Named(host),
                    }
                ),
            ],
            OtherWorldsRolled = rolled,
            GasGiantsUnknown = system.GasGiants is null,
            BeltsUnknown = system.AsteroidBelts is null,
            UnplacedWorlds = unplaced,
        };
    }

    // A star's worlds, innermost first, named by position: "A1", "A2"... out from star A, and
    // "A3A" for a satellite of A3. A satellite follows the world it orbits.
    private static IReadOnlyList<PlacedWorld> Named(Host host)
    {
        var worlds = new List<PlacedWorld>();
        var number = 0;
        var ordered = host
            .Worlds.Select((world, index) => (world, index))
            .OrderBy(item => item.world.Orbit)
            .ThenBy(item => item.index)
            .Select(item => item.world);
        foreach (var world in ordered)
        {
            if (!world.IsSatellite)
                number++;
            // The main world is the only satellite placed here, so it is "A" until
            // AddSatellites gives its world the rest and letters them in order.
            var name = $"{host.Group.Name}{number}{(world.IsSatellite ? "A" : "")}";
            worlds.Add(world with { Name = name });
        }
        return worlds;
    }

    /// <summary>
    /// Gives every world but the belts its satellites and rings. 1D less a number for the kind of
    /// world (gas giants 1, inner worlds 5, habitable zone worlds 4, outer worlds 3) is how many:
    /// a result of 0 is a ring and is rolled again, and less than 0 is none. Each satellite
    /// rolls 1D for what it is and, with <paramref name="sizeD6"/>, its Size. HOUSE RULES (the
    /// GM's): it then rolls for one of the orbits in its world's inclusion zone, every orbit as
    /// likely as another (<see cref="LastSatelliteOrbit"/>); a satellite over Size 2 is kept
    /// out of the first three (<see cref="FirstSatelliteOrbit"/>). A satellite is close in
    /// orbits 1 to 13 and far in 14 to 26. Satellites are lettered outwards from their world:
    /// "A3A", "A3B". The worlds need their Sizes first (<see cref="AddWorldSizes"/>), and the
    /// satellites are fitted to their worlds afterwards (<see cref="FitSatellites"/>).
    /// </summary>
    public static StarOrbitData AddSatellites(StarOrbitData system, Func<int> d6, Func<int> sizeD6)
    {
        if (!system.Known)
            return system;
        // A satellite main world's orbit is rolled first, so its place doesn't depend on how
        // many other satellites are rolled before it.
        var mainWorld = system
            .Groups.SelectMany(group => group.Worlds)
            .FirstOrDefault(world => world is { IsMainWorld: true, IsSatellite: true });
        var host = system
            .Groups.SelectMany(group => group.Worlds)
            .FirstOrDefault(world => world.HostsMainWorld);
        int? mainWorldSlot = null;
        if (mainWorld is not null && host is not null)
        {
            var last = LastSatelliteOrbit(host.Orbit, ZoneSize(host, mainWorld));
            if (mainWorld.Band == SatelliteBand.Close)
            {
                // A close main world (Lk) rolls among the close orbits of the zone.
                var first = FirstSatelliteOrbit(mainWorld.Size);
                var most = Math.Max(first, Math.Min(SatelliteSlotsPerBand, last));
                mainWorldSlot = first - 1 + FlatRoll(most - first + 1, d6) - 1;
            }
            else
                // HOUSE RULE (the GM's): a far main world (Sa) rolls among the far orbits of
                // the zone. When the zone has none it is put in the first far orbit, outside
                // the zone, so that it is still far.
                mainWorldSlot =
                    last > SatelliteSlotsPerBand
                        ? SatelliteSlotsPerBand + FlatRoll(last - SatelliteSlotsPerBand, d6) - 1
                        : SatelliteSlotsPerBand;
        }
        return system with
        {
            Groups =
            [
                .. system.Groups.Select(group =>
                    group with
                    {
                        Worlds = WithSatellites(group, mainWorld, mainWorldSlot, d6, sizeD6),
                    }
                ),
            ],
        };
    }

    private static IReadOnlyList<PlacedWorld> WithSatellites(
        StarGroup group,
        PlacedWorld? mainWorld,
        int? mainWorldSlot,
        Func<int> d6,
        Func<int> sizeD6
    )
    {
        // The rings are rolled again each time, so in theory without end. Stop at a number no
        // real world reaches.
        const int mostRings = 6;
        var zone = group.HabitableZone ?? 0;
        var worlds = new List<PlacedWorld>();
        foreach (var world in group.Worlds.Where(world => !world.IsSatellite))
        {
            // Satellites by slot, counted outwards: 13 close slots and then 13 far ones.
            var satellites = new SortedDictionary<int, PlacedWorld>();
            if (world.HostsMainWorld && mainWorld is not null && mainWorldSlot is { } taken)
                satellites[taken] = mainWorld;
            var rings = 0;
            if (world.Type != WorldType.AsteroidBelt)
            {
                var less =
                    IsGasGiant(world.Type) ? 1
                    : world.Orbit <= zone - 2 ? 5
                    : world.Orbit <= zone + 1 ? 4
                    : 3;
                var count = d6() - less;
                while (count == 0 && rings < mostRings)
                {
                    rings++;
                    count = d6() - less;
                }
                var last = LastSatelliteOrbit(world.Orbit, ZoneSize(world, mainWorld));
                for (var index = 0; index < count; index++)
                {
                    var type = SatelliteType(world.Orbit, zone, d6());
                    var size = RollSize(type, sizeD6);
                    // The Size that decides how close in it may be is the one it will have
                    // when it is fitted to its world: cut down to less than the world, unless
                    // it rolled exactly the world's Size and may yet be its double.
                    var fitted =
                        size is { } rolled && world.Size is { } parent && rolled != parent
                            ? Math.Max(0, Math.Min(rolled, parent - 1))
                            : size;
                    var first = FirstSatelliteOrbit(fitted);
                    var wanted = first - 1 + FlatRoll(Math.Max(last, first) - first + 1, d6) - 1;
                    // Two satellites can't share a slot: the second takes the closest free one
                    // it is allowed, and the outer of two equally close.
                    // RULES-ASSUMPTION: were every orbit it is allowed in the inclusion zone
                    // taken, it would go to the closest free one beyond the zone, not to one of
                    // the first three. With the zone a fifth of the gap that can't happen: the
                    // smallest zone has six orbits from the fourth, for at most six satellites.
                    var free = Enumerable
                        .Range(first - 1, 2 * SatelliteSlotsPerBand - (first - 1))
                        .Where(open => !satellites.ContainsKey(open))
                        .ToList();
                    var slot = (
                        free.Any(open => open < last) ? free.Where(open => open < last) : free
                    )
                        .OrderBy(open => Math.Abs(open - wanted))
                        .ThenByDescending(open => open)
                        .First();
                    satellites[slot] = new PlacedWorld(type, world.Orbit, world.DistanceAu)
                    {
                        IsSatellite = true,
                        Size = size,
                    };
                }
            }
            worlds.Add(world with { Rings = rings });
            var letter = 'A';
            foreach (var (slot, satellite) in satellites)
                worlds.Add(
                    satellite with
                    {
                        Name = $"{world.Name}{letter++}",
                        Band =
                            slot < SatelliteSlotsPerBand ? SatelliteBand.Close : SatelliteBand.Far,
                        SatelliteOrbit = SatelliteOrbits[slot],
                        SatelliteOrbitNumber = slot + 1,
                        // HOUSE RULE (the GM's): the rings are in the first orbits, one to an
                        // orbit and no further out than the third. A satellite among them is a
                        // shepherd.
                        IsShepherd = slot < Math.Min(rings, RingOrbits),
                    }
                );
        }
        return worlds;
    }

    /// <summary>
    /// Gives the other worlds a Size, rolled by kind, before they get their satellites. The main
    /// world has its UWP's, a belt is 0 and a gas giant's comes from the gas giant table when it
    /// is placed. The Big World a satellite main world orbits is made one Size larger than the
    /// main world when it rolls smaller.
    /// </summary>
    public static StarOrbitData AddWorldSizes(StarOrbitData system, Func<int> d6)
    {
        if (!system.Known)
            return system;
        var mainWorld = system
            .Groups.SelectMany(group => group.Worlds)
            .FirstOrDefault(world => world.IsMainWorld)
            ?.Size;
        PlacedWorld Sized(PlacedWorld world)
        {
            if (world.IsSatellite || world.Size is not null)
                return world;
            var size = RollSize(world.Type, d6);
            if (world.HostsMainWorld && size < mainWorld)
                size = mainWorld + 1;
            return world with { Size = size };
        }
        return system with
        {
            Groups =
            [
                .. system.Groups.Select(group =>
                    group with
                    {
                        Worlds = [.. group.Worlds.Select(Sized)],
                    }
                ),
            ],
        };
    }

    /// <summary>
    /// Fits every satellite to its world, and gives it its distance from the world. A satellite
    /// is smaller than its world, and is cut down to one less if it rolled as large or larger;
    /// only the first satellite may have rolled exactly its world's Size, which makes the two a
    /// double planet. A satellite whose Size no longer suits its kind of world changes kind.
    /// </summary>
    public static StarOrbitData FitSatellites(StarOrbitData system)
    {
        if (!system.Known)
            return system;
        return system with
        {
            Groups = [.. system.Groups.Select(group => group with { Worlds = Fitted(group) })],
        };
    }

    private static IReadOnlyList<PlacedWorld> Fitted(StarGroup group)
    {
        var worlds = group.Worlds;
        var sized = new List<PlacedWorld>();
        var index = 0;
        while (index < worlds.Count)
        {
            var world = worlds[index++];
            var satellites = new List<PlacedWorld>();
            while (index < worlds.Count && worlds[index].IsSatellite)
                satellites.Add(worlds[index++]);

            var size = world.Size;
            var rolled = satellites.Select(satellite => satellite.Size).ToList();
            // A satellite main world has the Size of its UWP, so the world it orbits is made
            // larger than it. Only when the main world is the first satellite may the two be
            // the same Size, as rolled: a double planet.
            for (var place = 0; place < satellites.Count; place++)
                if (
                    satellites[place].IsMainWorld
                    && rolled[place] is { } fixedSize
                    && size is { } host
                    && (host < fixedSize || (host == fixedSize && place > 0))
                )
                    size = fixedSize + 1;
            sized.Add(world with { Size = size });

            for (var place = 0; place < satellites.Count; place++)
            {
                var satellite = satellites[place];
                var own = rolled[place];
                // HOUSE RULE (the GM's): only the first satellite is checked for a double
                // planet; the rest must be smaller than their world.
                var twin = place == 0 && own is not null && own == size;
                var type = satellite.Type;
                if (!satellite.IsMainWorld && own is { } wanted)
                {
                    // Nothing is smaller than Size 0. Around a main world of unknown Size a
                    // satellite stays as rolled.
                    if (!twin && size is { } parent)
                        own = Math.Max(0, Math.Min(wanted, parent - 1));
                    type = FittedType(
                        type,
                        own.Value,
                        world.Type,
                        IsOuter(world.Orbit, group.HabitableZone)
                    );
                }
                sized.Add(
                    satellite with
                    {
                        Size = own,
                        IsDoublePlanet = twin,
                        Type = type,
                        RolledType = type != satellite.Type ? satellite.Type : null,
                        // The world's Size is settled by now, a satellite main world's host
                        // included.
                        SatelliteDistanceKm =
                            size is { } hostSize && satellite.SatelliteOrbitNumber is { } number
                                ? SatelliteDistanceKm(number, hostSize)
                                : null,
                    }
                );
            }
        }
        return sized;
    }

    // The inner worlds are those up to the orbit after the habitable zone, and the outer worlds
    // those beyond it.
    private static bool IsOuter(int orbit, int? habitableZone) => orbit > (habitableZone ?? 0) + 1;

    /// <summary>
    /// The kind of world a satellite is once it has its Size (HOUSE RULE, the GM's): it keeps
    /// its kind only while its Size still suits it. A Worldlet's satellites are Worldlets. Big,
    /// Rad, Storm and Inferno Worlds orbit only worlds of those four kinds. A satellite cut down
    /// under the least Size its kind can roll no longer suits it: 9 for a Big World, 7 for an
    /// Inferno and 2 for a Rad World or Storm World. The other kinds go down to Size 0. A
    /// satellite that has to change becomes the plain world of where it is: an Inner World (up
    /// to the orbit after the habitable zone) or an Ice World (beyond it).
    /// </summary>
    public static WorldType FittedType(WorldType type, int size, WorldType world, bool outer)
    {
        static bool Exotic(WorldType kind) =>
            kind
                is WorldType.BigWorld
                    or WorldType.RadWorld
                    or WorldType.StormWorld
                    or WorldType.Inferno;

        if (world == WorldType.Worldlet)
            return WorldType.Worldlet;
        // RULES-ASSUMPTION: the GM's rules don't mention gas giants. They are larger than any
        // world, so any kind of satellite may orbit one, and none is ever cut down.
        if (IsGasGiant(world))
            return type;
        // RULES-ASSUMPTION: the GM's latest wording is "become an Inner World". Beyond the
        // orbit after the habitable zone it is an Ice World, as in his earlier rule; Inner
        // Worlds are only rolled inside that.
        var plain = outer ? WorldType.IceWorld : WorldType.InnerWorld;
        // RULES-ASSUMPTION: the GM's rules don't say what a Big, Rad, Storm or Inferno World
        // becomes around a world of another kind (the main world included). It becomes the plain
        // world of where it is, as one that is cut down too far does.
        if (Exotic(type) && !Exotic(world))
            return plain;
        var least = type switch
        {
            WorldType.BigWorld => 9,
            WorldType.Inferno => 7,
            WorldType.RadWorld or WorldType.StormWorld => 2,
            _ => 0,
        };
        return size < least ? plain : type;
    }

    /// <summary>
    /// The most Population a satellite may have: the main world's less 2, and none at all for a
    /// satellite that <paramref name="rolled"/> an Inferno or a Rad World and became another
    /// kind, since nobody lives on those (HOUSE RULES, the GM's). Null is no limit, when the
    /// main world's Population isn't known.
    /// </summary>
    public static int? SatelliteMostPopulation(WorldType rolled, int? mainWorldPopulation) =>
        // RULES-ASSUMPTION: the GM's rule is for an Inferno or Rad World that was cut down. One
        // that changed kind because of the world it orbits is treated the same.
        rolled is WorldType.Inferno or WorldType.RadWorld
            ? 0
        : mainWorldPopulation is { } population ? Math.Max(0, population - 2)
        : null;

    // The Size of a world or satellite from the kind of world it is. The main world is never
    // rolled: its Size is its UWP's, and unknown stays unknown.
    private static int? RollSize(WorldType type, Func<int> d6)
    {
        switch (type)
        {
            case WorldType.MainWorld:
                return null;
            case WorldType.AsteroidBelt:
                return 0;
            case WorldType.Inferno:
                return 6 + d6();
            case WorldType.BigWorld:
                return d6() + d6() + 7;
            case WorldType.Worldlet:
                return Math.Max(0, d6() - 3);
            case WorldType.RadWorld or WorldType.StormWorld:
                return d6() + d6();
            default:
                // The standard Size: 2D-2, and a 10 is rolled again as 1D+9.
                var size = d6() + d6() - 2;
                return size == 10 ? d6() + 9 : size;
        }
    }

    /// <summary>
    /// Gives every world and satellite but the main world and the gas giants a UWP, generated
    /// from its Size by the kind of world it is. The other worlds have spaceports (F, G, H or
    /// Y), and none has more than the main world's Population less 1. HOUSE RULES (the GM's): a
    /// satellite has a Population modifier for where its world is, keeps the modifier of the
    /// kind it rolled if it has changed kind (and has nobody on it if it rolled an Inferno or a
    /// Rad World), and has at most the main world's Population less 2; and a world two or more
    /// Tech Levels above the main world rolls for a starport of its own.
    /// </summary>
    public static StarOrbitData AddProfiles(StarOrbitData system, Func<int> d6)
    {
        if (!system.Known)
            return system;
        var mainWorld = system
            .Groups.SelectMany(group => group.Worlds)
            .FirstOrDefault(world => world.IsMainWorld)
            ?.Uwp;
        static int? Digit(string? uwp, int index) =>
            uwp is not null
            && uwp.Length > index
            && SizeCodes.IndexOf(char.ToUpperInvariant(uwp[index])) is >= 0 and var value
                ? value
                : null;
        var mainWorldPopulation = Digit(mainWorld, 4);
        // The Tech Level follows the dash: StSAHPGL-T.
        var mainWorldTech =
            mainWorld is { Length: 9 } && mainWorld[7] == '-' ? Digit(mainWorld, 8) : null;

        PlacedWorld WithProfile(PlacedWorld world, int? habitableZone)
        {
            if (world.IsMainWorld || IsGasGiant(world.Type) || world.Size is not { } size)
                return world;
            var modifier = world.IsSatellite
                ? SatellitePopulationModifier(
                    world.RolledType ?? world.Type,
                    world.Type,
                    world.Orbit,
                    habitableZone ?? 0
                )
                : 0;
            int? most =
                world.IsSatellite
                    ? SatelliteMostPopulation(world.RolledType ?? world.Type, mainWorldPopulation)
                : mainWorldPopulation is { } population ? Math.Max(0, population - 1)
                : null;
            return world with
            {
                Uwp = Profile(world.Type, size, most, d6, modifier, mainWorldTech),
            };
        }

        return system with
        {
            Groups =
            [
                .. system.Groups.Select(group =>
                    group with
                    {
                        Worlds =
                        [
                            .. group.Worlds.Select(world =>
                                WithProfile(world, group.HabitableZone)
                            ),
                        ],
                    }
                ),
            ],
        };
    }

    /// <summary>
    /// What a satellite's Population roll has taken off it beyond its own kind's modifier (HOUSE
    /// RULES, the GM's). For where its world is: 4 when that is two or more orbits inside the
    /// habitable zone or two or more beyond it, and 2 in between. And a satellite that changed
    /// kind when it was fitted to its world keeps the modifier of the kind it
    /// <paramref name="rolled"/>, so the rest of that is taken off too when it is the larger.
    /// </summary>
    public static int SatellitePopulationModifier(
        WorldType rolled,
        WorldType fitted,
        int orbit,
        int habitableZone
    )
    {
        var where = orbit >= habitableZone - 1 && orbit <= habitableZone + 1 ? -2 : -4;
        // RULES-ASSUMPTION: the GM's rule keeps the modifier of the kind rolled. A Big, Rad or
        // Inferno World has none to keep, so one that becomes an Inner World or an Ice World
        // has that kind's modifier, as before: the larger of the two applies, not both.
        var kept = Math.Min(0, KindPopulationModifier(rolled) - KindPopulationModifier(fitted));
        return where + kept;
    }

    // The Population modifier of each kind of world.
    private static int KindPopulationModifier(WorldType type) =>
        type switch
        {
            WorldType.IceWorld or WorldType.StormWorld => -6,
            WorldType.InnerWorld => -4,
            _ => 0,
        };

    /// <summary>
    /// The UWP of a world that isn't the main world. Flux is one die less another. Atmosphere is
    /// Flux + Size; Hydrographics is Flux + Atmosphere, less 4 for an Atmosphere under 2 or over
    /// 9; Population is 2D-2 (a 10 is rolled again as 2D+3); Government is Flux + Population and
    /// Law is Flux + Government; the spaceport is Population less 1D; and the Tech Level is 1D
    /// and its modifiers. Each kind of world changes some of these.
    /// <paramref name="populationModifier"/> is added to the Population roll with the kind's
    /// own. With <paramref name="mainWorldTech"/>, a world two or more Tech Levels above it
    /// rolls 2D+2 for a starport (A to E) in place of its spaceport, and keeps the spaceport on
    /// a result of none.
    /// </summary>
    public static string Profile(
        WorldType type,
        int size,
        int? mostPopulation,
        Func<int> d6,
        int populationModifier = 0,
        int? mainWorldTech = null
    )
    {
        int Flux() => d6() - d6();
        static char Code(int value) => SizeCodes[Math.Clamp(value, 0, SizeCodes.Length - 1)];

        // An Inferno is YSB0000-0: nothing about it is rolled but its Size.
        if (type == WorldType.Inferno)
            return $"Y{Code(size)}B0000-0";

        int atmosphere = 0,
            hydrographics = 0;
        // A belt is St000PGL-T: no atmosphere or water.
        if (type != WorldType.AsteroidBelt)
        {
            var air = Flux() + size + (type == WorldType.StormWorld ? 4 : 0);
            atmosphere = size == 0 ? 0 : Math.Clamp(air, 0, 15);
            var water =
                Flux()
                + atmosphere
                + (atmosphere is < 2 or > 9 ? -4 : 0)
                + (type is WorldType.InnerWorld or WorldType.StormWorld ? -4 : 0);
            hydrographics = size < 2 ? 0 : Math.Clamp(water, 0, 10);
        }

        // A Rad World is StSAH000-0: nobody lives there.
        var population = 0;
        if (type != WorldType.RadWorld)
        {
            population = d6() + d6() - 2;
            if (population == 10)
                population = d6() + d6() + 3;
            population = Math.Max(
                0,
                population + KindPopulationModifier(type) + populationModifier
            );
            if (mostPopulation is { } most)
                population = Math.Min(population, most);
        }
        // HOUSE RULE (the GM's): a world with nobody on it has no Government, Law or Tech
        // Level, whatever the rolls would give, and so no spaceport.
        if (population == 0)
            return $"Y{Code(size)}{Code(atmosphere)}{Code(hydrographics)}000-0";

        var government = Math.Clamp(Flux() + population, 0, 15);
        var law = Math.Clamp(Flux() + government, 0, 18);
        var port = (population - d6()) switch
        {
            >= 4 => 'F',
            3 => 'G',
            1 or 2 => 'H',
            _ => 'Y',
        };
        var tech = Math.Max(
            0,
            d6()
                + (port == 'F' ? 1 : 0)
                + size switch
                {
                    <= 1 => 2,
                    <= 4 => 1,
                    _ => 0,
                }
                + (atmosphere is <= 3 or >= 10 ? 1 : 0)
                + hydrographics switch
                {
                    9 => 1,
                    10 => 2,
                    _ => 0,
                }
                + population switch
                {
                    <= 5 => 1,
                    9 => 2,
                    >= 10 => 4,
                    _ => 0,
                }
                + government switch
                {
                    0 or 5 => 1,
                    13 => -2,
                    _ => 0,
                }
        );
        // HOUSE RULE (the GM's): a Tech Level two or more above the main world's needs a
        // starport of its own to explain it. Roll 2D+2 on the starport table (so only a 2 gives
        // an A); a result of X, none, leaves the spaceport. The Tech Level stays as rolled.
        if (mainWorldTech is { } mainTech && tech >= mainTech + 2)
            port = (d6() + d6() + 2) switch
            {
                <= 4 => 'A',
                <= 6 => 'B',
                <= 8 => 'C',
                9 => 'D',
                <= 11 => 'E',
                _ => port,
            };
        return $"{port}{Code(size)}{Code(atmosphere)}{Code(hydrographics)}{Code(population)}{Code(government)}{Code(law)}-{Code(tech)}";
    }

    /// <summary>The multiplier of a satellite orbit, from its number: 1 (Ay) to 26 (Zee).</summary>
    public static int SatelliteOrbitMultiplier(int orbitNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(orbitNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            orbitNumber,
            SatelliteOrbitMultipliers.Length
        );
        return SatelliteOrbitMultipliers[orbitNumber - 1];
    }

    /// <summary>
    /// A world's diameter in thousands of miles, from its Size: the Size itself for a world,
    /// and the gas giant table's diameter for a gas giant (Size 20 and up).
    /// </summary>
    public static double DiameterThousandMiles(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        if (size >= SmallestGasGiantSize)
            return GasGiantDiameters[
                Math.Min(size - SmallestGasGiantSize, GasGiantDiameters.Length - 1)
            ];
        // RULES-ASSUMPTION: a Size 0 world would put every satellite at its centre. It is under
        // a thousand miles across, so it counts as half a thousand.
        return size == 0 ? 0.5 : size;
    }

    /// <summary>
    /// How far a satellite is from the centre of its world, in km: the orbit's multiplier times
    /// the world's diameter in thousands of miles is the distance in thousands of km (T5's
    /// rule of thumb, which puts Luna 400,000 km from a Size 8 world).
    /// </summary>
    public static double SatelliteDistanceKm(int orbitNumber, int hostSize) =>
        SatelliteOrbitMultiplier(orbitNumber) * DiameterThousandMiles(hostSize) * 1000;

    /// <summary>
    /// A satellite's distance as it is shown: whole megametres (thousands of km), however far,
    /// rounded half away from zero.
    /// </summary>
    public static string SatelliteDistanceText(double km) =>
        Math.Round(km / 1000, MidpointRounding.AwayFromZero)
            .ToString("#,0", System.Globalization.CultureInfo.InvariantCulture) + " MM";

    /// <summary>A Size as it is written in a UWP: 0 to 9, then A, B, C... without I or O.</summary>
    public static string SizeCode(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(size, SizeCodes.Length);
        return SizeCodes[size].ToString();
    }

    private static bool IsGasGiant(WorldType type) =>
        type is WorldType.LargeGasGiant or WorldType.SmallGasGiant or WorldType.IceGiant;

    /// <summary>
    /// How far out a world's inclusion zone reaches, in km (HOUSE RULE, the GM's): its
    /// satellites are no further from it than a fifth of the distance between its orbit and
    /// the next orbit in, or of its distance from its star when it is in orbit 0.
    /// </summary>
    public static double SatelliteZoneKm(int orbit)
    {
        var gap =
            StarOrbits.OrbitDistanceAu(orbit)
            - (orbit > StarOrbits.FirstOrbit ? StarOrbits.OrbitDistanceAu(orbit - 1) : 0);
        return gap * KmPerAu * SatelliteZoneShare;
    }

    /// <summary>
    /// The last satellite orbit (1 to 26) in the inclusion zone of a world in
    /// <paramref name="orbit"/> around its star (<see cref="SatelliteZoneKm"/>). A world of
    /// unknown Size has all 26.
    /// </summary>
    public static int LastSatelliteOrbit(int orbit, int? hostSize)
    {
        if (hostSize is not { } size)
            return SatelliteOrbitMultipliers.Length;
        var furthest = SatelliteZoneKm(orbit);
        // The largest gas giant in the closest orbit still has nine orbits in its zone.
        var last = 1;
        for (var number = 2; number <= SatelliteOrbitMultipliers.Length; number++)
            if (SatelliteDistanceKm(number, size) <= furthest)
                last = number;
        return last;
    }

    /// <summary>The rings of a world are in its first orbits, no further out than this.</summary>
    public const int RingOrbits = 3;

    /// <summary>
    /// The first satellite orbit a satellite of this Size may be in (HOUSE RULE, the GM's): the
    /// first three orbits are for rings and for satellites of Size 2 or less, so a larger one
    /// starts at the fourth.
    /// </summary>
    public static int FirstSatelliteOrbit(int? size) => size > 2 ? RingOrbits + 1 : 1;

    // The Size that decides a world's inclusion zone. The world a satellite main world orbits
    // is made one Size larger than the main world unless the two turn out a double planet, so
    // at the same Size it counts as one larger: the zone can only come out smaller for it.
    private static int? ZoneSize(PlacedWorld world, PlacedWorld? mainWorld) =>
        world.HostsMainWorld && world.Size is { } size && size == mainWorld?.Size
            ? size + 1
            : world.Size;

    // A roll from 1 to most, every number as likely as another, from six-sided dice: two dice
    // are read as one of 36 numbers (the first die counts sixes), which is rolled again when it
    // is above the last whole round of 1 to most, and otherwise counted round 1 to most.
    private static int FlatRoll(int most, Func<int> d6)
    {
        var limit = 36 - 36 % most;
        while (true)
        {
            var value = (d6() - 1) * 6 + d6();
            if (value <= limit)
                return (value - 1) % most + 1;
        }
    }

    /// <summary>
    /// What a satellite is, for a 1D roll: one table for the satellites of worlds up to the orbit
    /// after the habitable zone, and another for those of worlds beyond it.
    /// </summary>
    public static WorldType SatelliteType(int orbit, int habitableZone, int roll)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roll, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roll, 6);
        return (orbit <= habitableZone + 1 ? InnerWorlds : OuterSatellites)[roll - 1];
    }

    /// <summary>
    /// A group's habitable zone orbit. HOUSE RULE (the GM's): it is that of the group's brightest
    /// star (<see cref="OrbitalPeriods.StarLuminosity"/>; the first of equals), moved out for the
    /// light of its companions: the zone's distance times the square root of the light of all
    /// its stars over the brightest's, then the orbit nearest that distance on a log scale (the
    /// inner of two equally near). In practice a pair of near-equal stars moves it out an orbit
    /// and an uneven pair not at all.
    /// </summary>
    public static int GroupHabitableZone(StarGroup group)
    {
        var brightest = group.Stars.MaxBy(placed => OrbitalPeriods.StarLuminosity(placed.Star))!;
        var zone = HabitableZone(brightest.Star);
        var light = OrbitalPeriods.StarLuminosity(brightest.Star);
        if (group.Stars.Count < 2 || light <= 0)
            return zone;
        var total = group.Stars.Sum(placed => OrbitalPeriods.StarLuminosity(placed.Star));
        return NearestOrbit(StarOrbits.OrbitDistanceAu(zone) * Math.Sqrt(total / light));
    }

    /// <summary>The orbit nearest a distance in AU, on a log scale; the inner of two equally near.</summary>
    public static int NearestOrbit(double distanceAu)
    {
        // Within a tolerance, so that a pair of equal stars at orbit 0 (0.2 AU, moved to 0.28 AU,
        // exactly between 0.2 and 0.4 on a log scale) stays at orbit 0 whatever the rounding.
        const double tolerance = 1e-9;
        var best = StarOrbits.FirstOrbit;
        for (var orbit = StarOrbits.FirstOrbit + 1; orbit <= StarOrbits.LastOrbit; orbit++)
            if (
                Math.Abs(Math.Log(StarOrbits.OrbitDistanceAu(orbit) / distanceAu))
                < Math.Abs(Math.Log(StarOrbits.OrbitDistanceAu(best) / distanceAu)) - tolerance
            )
                best = orbit;
        return best;
    }

    /// <summary>
    /// The habitable zone orbit of a star, from its spectral type and size. A group's habitable
    /// zone is <see cref="GroupHabitableZone"/>.
    /// </summary>
    public static int HabitableZone(SystemStar star)
    {
        // RULES-ASSUMPTION: the table has no brown dwarfs, black holes, neutron stars or pulsars,
        // nor the L, T and Y types. They get orbit 0, like the dimmest stars in the table.
        var row = star.SpectralType is { } type ? SpectralRows.IndexOf(type) : -1;
        if (star.Kind == StarKind.WhiteDwarf)
            // A white dwarf written "D" or "DA" has no row; every row but O gives 0.
            return row >= 0 && !star.Code.StartsWith('D')
                ? HabitableZones[row, WhiteDwarfColumn]
                : 0;
        if (star.Kind != StarKind.Star || row < 0)
            return 0;
        var column = star.Size switch
        {
            "Ia" => 0,
            // RULES-ASSUMPTION: the table has Ia and Ib only. Iab and a plain I use the Ib column.
            "Iab" or "Ib" or "I" => 1,
            "II" => 2,
            "III" => 3,
            "IV" => 4,
            "VI" => 6,
            _ => MainSequenceColumn,
        };
        var orbit = HabitableZones[row, column];
        // The table is blank for M IV and for O, B and A VI, because star generation can't
        // produce them. Older data and GM overrides can (the data has 181 M IV and 3 A VI stars),
        // and the GM's rule is that they fall back to size V: an M IV star is treated as M V.
        return orbit >= 0 ? orbit : HabitableZones[row, MainSequenceColumn];
    }

    /// <summary>A gas giant's orbit relative to the habitable zone, for a 2D roll.</summary>
    public static int GasGiantOffset(WorldType type, int roll) =>
        type switch
        {
            WorldType.LargeGasGiant => roll - 5,
            WorldType.SmallGasGiant => roll - 4,
            WorldType.IceGiant => roll - 1,
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

    /// <summary>A belt's orbit relative to the habitable zone, for a 2D roll.</summary>
    public static int BeltOffset(int roll) => roll - 3;

    /// <summary>The orbit of an other world, for a 2D roll (the World1 column).</summary>
    public static int World1Orbit(int roll)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roll, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roll, 12);
        return World1Orbits[roll - 2];
    }

    /// <summary>The orbit of the last other world, for a 2D roll (the World2 column).</summary>
    public static int World2Orbit(int roll)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roll, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roll, 12);
        return 19 - roll;
    }

    /// <summary>
    /// What an other world is, for a 1D roll: one table up to the orbit after the habitable zone
    /// (the inner and habitable zone worlds) and another beyond it (the outer worlds).
    /// </summary>
    public static WorldType OtherWorldType(int orbit, int habitableZone, int roll)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roll, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roll, 6);
        return (orbit <= habitableZone + 1 ? InnerWorlds : OuterWorlds)[roll - 1];
    }

    /// <summary>
    /// The orbit at a star's surface, for the stars large enough to engulf orbits (sizes Ia, Ib,
    /// II and III); null for the rest. The star's first orbit is the one after it.
    /// </summary>
    public static int? SurfaceOrbit(SystemStar star)
    {
        if (star.Kind != StarKind.Star || star.SpectralType is not { } type)
            return null;
        var table = star.Size switch
        {
            "Ia" => SurfaceIa,
            // RULES-ASSUMPTION: as for the habitable zone, Iab and a plain I use the Ib column.
            "Iab" or "Ib" or "I" => SurfaceIb,
            "II" => SurfaceII,
            "III" => SurfaceIII,
            _ => null,
        };
        var row = SpectralRows.IndexOf(type);
        if (table is null || row < 0)
            return null;
        var value = row * 10 + (star.SpectralDecimal ?? 0);
        // RULES-ASSUMPTION: the table lists types at intervals (A0, A5-G0, G5...) and starts at
        // A0. A star between two entries uses the earlier one (an F8 Ia star uses A0-F5), and O
        // and B stars use the first entry.
        var orbit = table[0].Orbit;
        foreach (var entry in table)
            if (entry.From <= value)
                orbit = entry.Orbit;
        return orbit;
    }

    /// <summary>
    /// HOUSE RULE (the GM's): a group that is a binary pair with a star of size III or larger
    /// has its preclusion zone this many orbits further out than the largest star's surface, so
    /// that two giants have room side by side.
    /// </summary>
    public const int BinaryGiantPreclusionOrbits = 2;

    /// <summary>
    /// The last orbit precluded around a group: the surface of its largest star (sizes Ia, Ib, II
    /// and III, <see cref="SurfaceOrbit"/>), and <see cref="BinaryGiantPreclusionOrbits"/>
    /// further out for a binary pair (HOUSE RULE). Null when no star engulfs an orbit.
    /// </summary>
    public static int? PrecludedOrbit(StarGroup group)
    {
        var surface = group.Stars.Select(placed => SurfaceOrbit(placed.Star)).Max();
        if (surface is not { } orbit)
            return null;
        if (group.Stars.Count > 1)
            orbit += BinaryGiantPreclusionOrbits;
        return Math.Min(orbit, StarOrbits.LastOrbit);
    }

    /// <summary>
    /// The orbits around a star that a world may take. The Primary has orbits out to 19 and
    /// another star out to its own orbit less 3, so a Close star in orbit 2 or less has none.
    /// Orbits in the preclusion zone (<see cref="PrecludedOrbit"/>) are precluded.
    /// </summary>
    public static IReadOnlyList<int> UsableOrbits(StarGroup group, IReadOnlyList<StarGroup> groups)
    {
        var last = group.Orbit is { } own ? own - 3 : LastPrimaryOrbit;
        var first = PrecludedOrbit(group) is { } precluded ? precluded + 1 : StarOrbits.FirstOrbit;
        // RULES-ASSUMPTION: an orbit of the Primary that holds another star can't hold a world
        // as well, though the rules only say how many orbits each star has.
        var taken = group.Orbit is null
            ? groups.Select(other => other.Orbit).OfType<int>().ToHashSet()
            : [];
        var orbits = new List<int>();
        for (var orbit = first; orbit <= last; orbit++)
            if (!taken.Contains(orbit))
                orbits.Add(orbit);
        return orbits;
    }

    private sealed class Host(StarGroup group, IReadOnlyList<StarGroup> groups)
    {
        private readonly List<int> _free = [.. UsableOrbits(group, groups)];

        public StarGroup Group { get; } = group;
        public int HabitableZone { get; } = GroupHabitableZone(group);
        public List<PlacedWorld> Worlds { get; } = [];
        public bool HasFreeOrbit => _free.Count > 0;

        // "If an orbit is duplicated or precluded, adjust to an adjacent or the closest possible
        // orbit." Of two equally close orbits the outer one is taken.
        public int? Closest(int target) =>
            _free.Count == 0
                ? null
                : _free
                    .OrderBy(orbit => Math.Abs(orbit - target))
                    .ThenByDescending(orbit => orbit)
                    .First();

        public void Take(int orbit, PlacedWorld[] worlds)
        {
            _free.Remove(orbit);
            Worlds.AddRange(worlds);
        }
    }
}
