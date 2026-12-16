namespace MTU.Core;

/// <summary>A star in an orrery group. Colour is the key the Stars and Orbits table colours
/// it by: the spectral letter, "D" for a white dwarf, or the code of a brown dwarf or remnant.</summary>
public sealed record OrreryStar(string Id, string Designation, string Code, string Colour)
{
    /// <summary>For a star large enough to engulf orbits (sizes Ia, Ib, II and III), the orbit
    /// at its surface; the orrery draws it that large. Null for the rest.</summary>
    public int? SurfaceOrbit { get; init; }
}

/// <summary>
/// A star group in the orrery. The Primary group is at the centre with no orbit; the others
/// orbit it at <see cref="DistanceAu"/>, taking <see cref="PeriodDays"/>, from
/// <see cref="StartDegrees"/> at the epoch.
/// </summary>
public sealed record OrreryGroup(
    string Id,
    string Name,
    double? DistanceAu,
    double? PeriodDays,
    double StartDegrees,
    IReadOnlyList<OrreryStar> Stars
)
{
    /// <summary>The group's orbit around the Primary. Null for the Primary group.</summary>
    public int? Orbit { get; init; }

    /// <summary>The last orbit precluded around the group (<see cref="WorldPlacement.PrecludedOrbit"/>):
    /// its stars are drawn inside the orbit after it. Null when no star engulfs an orbit.</summary>
    public int? PrecludedOrbit { get; init; }

    /// <summary>The orbit of the group's habitable zone (<see cref="StarGroup.HabitableZone"/>);
    /// the Orrery shades HZ−1 to HZ+1. Null when it isn't known.</summary>
    public int? HabitableZone { get; init; }

    /// <summary>For a group of more than one star, how long its stars take to turn about their
    /// centre of mass, in days (<see cref="Orrery.PairSeparationAu"/>). Null for a single star.</summary>
    public double? PairPeriodDays { get; init; }

    /// <summary>For a group of more than one star, their angle about their centre of mass at
    /// the epoch. 0 for a single star.</summary>
    public double PairStartDegrees { get; init; }
}

/// <summary>
/// A world or satellite in the orrery. A world orbits its group <see cref="ParentId"/> at
/// <see cref="Distance"/> AU; a satellite orbits its world at <see cref="Distance"/> km. Both
/// start at <see cref="StartDegrees"/> at the epoch and turn on their axes from
/// <see cref="RotationStartDegrees"/>. Kind and Lock are names, so the page needs no enum
/// numbers.
/// </summary>
public sealed record OrreryWorld(
    string Id,
    string ParentId,
    string Name,
    string Kind,
    string Style,
    bool IsSatellite,
    int? Size,
    double? Distance,
    double? PeriodDays,
    double StartDegrees,
    double? DayHours,
    double RotationStartDegrees,
    string Lock
)
{
    /// <summary>A world's orbit around its group (0 to 20), or a satellite's around its world
    /// (1 to 26). The orrery spaces orbits by number.</summary>
    public int? Orbit { get; init; }

    /// <summary>True for a satellite as large as its world: the two are a double planet, drawn
    /// either side of their centre of mass.</summary>
    public bool IsDoublePlanet { get; init; }

    /// <summary>For a double planet's satellite, the satellite orbit (1 to 26) that both
    /// bodies are drawn on around their centre of mass: the one nearest half their separation
    /// (<see cref="Orrery.PairOrbit"/>). Null otherwise.</summary>
    public int? PairOrbit { get; init; }

    /// <summary>The UWP (<see cref="PlacedWorld.Uwp"/>): the main world's from the data, a
    /// generated one for the others, none for a gas giant. The Orrery draws the world's surface,
    /// water, clouds and population from it.</summary>
    public string? Uwp { get; init; }

    /// <summary>The world's rings (<see cref="PlacedWorld.Rings"/>), 0 for none. The orrery
    /// draws them out to satellite orbit 1, 2 or 3 for 1, 2 or 3 rings (and 3 for more).</summary>
    public int Rings { get; init; }

    /// <summary>True for both parts of a belt main world: its belt (<see cref="Orrery.BeltSuffix"/>,
    /// drawn without a label) and the worldlet in it that stands for the main world, drawn as small
    /// as the smallest moons.</summary>
    public bool IsBeltMainWorld { get; init; }
}

/// <summary>A system as the orrery draws it. Known is false when there is no stellar data.</summary>
public sealed record OrreryModel(
    bool Known,
    IReadOnlyList<OrreryGroup> Groups,
    IReadOnlyList<OrreryWorld> Worlds
);

/// <summary>
/// The Orrery: the system's stars and worlds as a model the page animates. Every body starts at
/// a seeded angle at the epoch, day 1 of year 0 of the Imperial calendar, and every world and
/// satellite at a seeded rotation, so a system is always the same. ARCHITECTURE.md (Orrery)
/// has the detail.
/// </summary>
public static class Orrery
{
    /// <summary>
    /// The <see cref="SeededRandom"/> label for the start angles. Every group rolls one angle and
    /// every world and satellite two (its orbit, then its rotation), in list order, and then
    /// every group of more than one star one more (its stars' angle about their centre of
    /// mass). Changing the label or the rolls moves every body.
    /// </summary>
    public const string PhaseSeedLabel = "orrery-phases";

    /// <summary>Added to a belt main world's id for its belt; the main world's own id is its
    /// worldlet's, so the Stars and Orbits table focuses on that.</summary>
    public const string BeltSuffix = "#belt";

    /// <summary>Days in the Imperial year.</summary>
    public const int DaysPerImperialYear = 365;

    /// <summary>Days since the epoch, day 1 of year 0, of an Imperial date (negative before it).</summary>
    public static long ElapsedDays(int year, int day) => (long)year * DaysPerImperialYear + day - 1;

    public static OrreryModel Describe(SelectedWorld world)
    {
        var system = WorldPlacement.Describe(world);
        return Build(
            system,
            SeededRandom.ForSystem(world.SectorAbbreviation, world.Hex, PhaseSeedLabel).NextDouble
        );
    }

    /// <summary>The model of a placed system, with the start angles from
    /// <paramref name="nextDouble"/> (0 up to 1).</summary>
    public static OrreryModel Build(StarOrbitData system, Func<double> nextDouble)
    {
        if (!system.Known)
            return new OrreryModel(false, [], []);
        double Angle() => nextDouble() * 360;

        var groups = new List<OrreryGroup>();
        var worlds = new List<OrreryWorld>();
        foreach (var group in system.Groups)
        {
            var groupId = "g:" + group.Name;
            groups.Add(
                new OrreryGroup(
                    groupId,
                    group.Name,
                    group.DistanceAu,
                    group.PeriodDays,
                    Angle(),
                    [
                        .. group.Stars.Select(placed => new OrreryStar(
                            "s:" + placed.Star.Designation,
                            placed.Star.Designation,
                            placed.Star.Code,
                            Colour(placed.Star)
                        )
                        {
                            SurfaceOrbit = WorldPlacement.SurfaceOrbit(placed.Star),
                        }),
                    ]
                )
                {
                    Orbit = group.Orbit,
                    PrecludedOrbit = WorldPlacement.PrecludedOrbit(group),
                    HabitableZone = group.HabitableZone,
                }
            );
            string? worldId = null;
            foreach (var placed in group.Worlds)
            {
                var id = "w:" + placed.Name;
                if (!placed.IsSatellite)
                    worldId = id;
                var orbit = Angle();
                var rotation = Angle();
                // A belt main world is drawn as its belt, with a worldlet in it as the main world,
                // which carries its name, profile and population and stands for where its starport
                // is. The belt takes the main world's angles, so no other body moves.
                var beltMainWorld = placed is { IsMainWorld: true, Type: WorldType.AsteroidBelt };
                if (beltMainWorld)
                    worlds.Add(
                        new OrreryWorld(
                            id + BeltSuffix,
                            groupId,
                            placed.Name,
                            placed.Type.ToString(),
                            "belt",
                            false,
                            placed.Size,
                            placed.DistanceAu,
                            placed.PeriodDays,
                            orbit,
                            placed.DayHours,
                            rotation,
                            placed.Lock.ToString()
                        )
                        {
                            Orbit = placed.Orbit,
                            IsBeltMainWorld = true,
                        }
                    );
                worlds.Add(
                    new OrreryWorld(
                        id,
                        placed.IsSatellite ? worldId ?? groupId : groupId,
                        placed.Name,
                        beltMainWorld ? nameof(WorldType.Worldlet) : placed.Type.ToString(),
                        Style(placed),
                        placed.IsSatellite,
                        placed.Size,
                        placed.IsSatellite ? placed.SatelliteDistanceKm : placed.DistanceAu,
                        placed.PeriodDays,
                        orbit,
                        placed.DayHours,
                        rotation,
                        placed.Lock.ToString()
                    )
                    {
                        Orbit = placed.IsSatellite ? placed.SatelliteOrbitNumber : placed.Orbit,
                        IsDoublePlanet = placed.IsDoublePlanet,
                        PairOrbit =
                            placed.IsDoublePlanet && placed.SatelliteOrbitNumber is { } number
                                ? PairOrbit(number)
                                : null,
                        Uwp = placed.Uwp,
                        Rings = placed.Rings,
                        IsBeltMainWorld = beltMainWorld,
                    }
                );
            }
        }
        // Rolled last, so the pairs' angles move none of the other bodies.
        for (var index = 0; index < groups.Count; index++)
            if (PairPeriodDays(system.Groups[index]) is { } pairDays)
                groups[index] = groups[index] with
                {
                    PairPeriodDays = pairDays,
                    PairStartDegrees = Angle(),
                };
        return new OrreryModel(true, groups, worlds);
    }

    /// <summary>
    /// How far apart a group's stars are taken to be, in AU, for their period about each
    /// other: half the distance of the group's first orbit, orbit 0 or the orbit after its
    /// preclusion zone (<see cref="WorldPlacement.PrecludedOrbit"/>), so the pair is well inside it.
    /// </summary>
    // RULES-ASSUMPTION: the rules give a companion star no separation or period. This is the
    // GM's choice, used by the Orrery and the Stars and Orbits table's pair period.
    public static double PairSeparationAu(StarGroup group)
    {
        var first = WorldPlacement.PrecludedOrbit(group) is { } precluded
            ? Math.Min(precluded + 1, StarOrbits.LastOrbit)
            : StarOrbits.FirstOrbit;
        return StarOrbits.OrbitDistanceAu(first) / 2;
    }

    /// <summary>
    /// How long a group's stars take to turn about their centre of mass, in days: Kepler's
    /// period for <see cref="PairSeparationAu"/> and their mass together. Null for a single star.
    /// </summary>
    public static double? PairPeriodDays(StarGroup group) =>
        group.Stars.Count > 1
            ? OrbitalPeriods.StarOrbitDays(PairSeparationAu(group), group.SolarMasses)
            : null;

    /// <summary>
    /// The satellite orbit each body of a double planet is drawn on around their centre of
    /// mass. The two are as large as each other, so each is half their separation from it: the
    /// orbit whose multiplier is nearest half the satellite orbit's (the inner one on a tie, and
    /// never inside Ay). A far binary at orbit 18 (200 diameters apart) is drawn on orbit 16
    /// (100), so the pair keeps its separation.
    /// </summary>
    public static int PairOrbit(int satelliteOrbitNumber)
    {
        var half = WorldPlacement.SatelliteOrbitMultiplier(satelliteOrbitNumber) / 2.0;
        var best = 1;
        for (var number = 2; number <= satelliteOrbitNumber; number++)
            if (
                Math.Abs(WorldPlacement.SatelliteOrbitMultiplier(number) - half)
                < Math.Abs(WorldPlacement.SatelliteOrbitMultiplier(best) - half)
            )
                best = number;
        return best;
    }

    // As the Stars and Orbits table colours its rows.
    private static string Colour(SystemStar star) =>
        star.Kind switch
        {
            StarKind.Star => star.SpectralType?.ToString() ?? "",
            StarKind.WhiteDwarf => "D",
            _ => star.Code,
        };

    private static string Style(PlacedWorld placed) =>
        placed switch
        {
            { IsMainWorld: true } => "main",
            { Type: WorldType.LargeGasGiant or WorldType.SmallGasGiant or WorldType.IceGiant } =>
                "giant",
            { Type: WorldType.AsteroidBelt } => "belt",
            _ => "other",
        };
}
