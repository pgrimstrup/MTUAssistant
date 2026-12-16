using System.Globalization;

namespace MTU.Core;

/// <summary>
/// Rough masses of stars and worlds, and the orbital periods that follow from them by Kepler's
/// third law: a star group's year around the Primary, a world's year around its star and a
/// satellite's orbit around its world. ARCHITECTURE.md (Masses and orbital periods) has the
/// detail and the assumptions.
/// </summary>
public static class OrbitalPeriods
{
    /// <summary>Days in a year of Kepler's law with distances in AU and masses in solar masses.</summary>
    public const double DaysPerYear = 365.25;

    public const double EarthMassesPerJupiter = 317.83;
    public const double JupiterMassesPerSun = 1047.57;
    public const double EarthMassesPerSun = EarthMassesPerJupiter * JupiterMassesPerSun;

    // G times the Earth's mass, in km³/s².
    private const double EarthGravitationalParameter = 398_600.4418;

    // The anchors of the mass tables: the spectral type and decimal (O0 is 0, B0 10, A0 20, F0
    // 30, G0 40, K0 50, M0 60) of each entry. A star between two anchors is read between them on
    // a log scale. M9 is the last.
    private static readonly int[] MassAnchors =
    [
        0,
        5,
        10,
        15,
        20,
        25,
        30,
        35,
        40,
        45,
        50,
        55,
        60,
        65,
        69,
    ];
    private const string SpectralOrder = "OBAFGKM";

    // RULES-ASSUMPTION: the rules give no stellar masses. These are rough figures for observed
    // stars of each type and size, in solar masses, at the anchors above (O0, O5, B0 ... M5, M9).
    // O0 to O4 and the giants and supergiants are best guesses.
    private static readonly double[] MainSequenceMasses =
    [
        90,
        40,
        17.7,
        3.8,
        2.2,
        1.9,
        1.6,
        1.33,
        1.06,
        0.93,
        0.88,
        0.70,
        0.57,
        0.16,
        0.08,
    ];

    // Subgiants: a little more massive than the main sequence. An M IV star can't be generated,
    // and uses the M V masses, as the habitable zone table's blanks do.
    private static readonly double[] SubgiantMasses =
    [
        90,
        45,
        20,
        5,
        2.6,
        2.2,
        1.9,
        1.6,
        1.4,
        1.3,
        1.2,
        1.1,
        0.57,
        0.16,
        0.08,
    ];

    private static readonly double[] GiantMasses =
    [
        100,
        50,
        20,
        7,
        4,
        3.5,
        3,
        2.5,
        2.5,
        2.5,
        2.5,
        2.0,
        1.8,
        1.5,
        1.2,
    ];

    private static readonly double[] BrightGiantMasses =
    [
        110,
        60,
        25,
        12,
        8,
        7,
        6,
        5.5,
        5,
        5,
        5,
        5,
        5,
        5,
        5,
    ];

    private static readonly double[] SupergiantMasses =
    [
        120,
        70,
        30,
        20,
        16,
        13,
        12,
        10,
        10,
        10,
        12,
        13,
        13,
        15,
        15,
    ];

    private static readonly double[] BrightSupergiantMasses =
    [
        150,
        90,
        40,
        25,
        20,
        17,
        15,
        14,
        13,
        14,
        16,
        18,
        20,
        22,
        25,
    ];

    // RULES-ASSUMPTION: subdwarfs are a fifth less massive than main sequence stars of their type.
    private const double SubdwarfShare = 0.8;

    // RULES-ASSUMPTION: typical masses of stellar remnants, in solar masses.
    public const double WhiteDwarfMass = 0.6;
    public const double NeutronStarMass = 1.4;
    public const double BlackHoleMass = 10;

    // RULES-ASSUMPTION: a star with no spectral decimal is read as a 5, the middle of its type.
    private const int MissingDecimal = 5;

    // The masses of gas giants in Jupiter masses, from Size L (20) to Size Y (32). The table
    // names M (Neptune), R (Saturn), T (Jupiter) and U to X (2, 4, 6 and 8 Jupiter masses).
    // RULES-ASSUMPTION: L, N, P, Q and S are read between those on a log scale, and Y ("more
    // than 10") is 12.
    private const int SmallestGasGiantSize = 20;
    private static readonly double[] GasGiantMasses =
    [
        0.03,
        0.054,
        0.08,
        0.13,
        0.2,
        0.299,
        0.55,
        1,
        2,
        4,
        6,
        8,
        12,
    ];

    /// <summary>The Size of a brown dwarf: T5 makes every brown dwarf a Size Y gas giant.</summary>
    public const int BrownDwarfSize = 32;

    // RULES-ASSUMPTION: Ice Worlds and Worldlets are about half the Earth's density; every other
    // world is as dense as the Earth.
    private const double IcyDensity = 0.5;

    /// <summary>
    /// A star's mass in solar masses. A star is read from a table of observed stars by its type
    /// and size, between the decimals the table lists. A brown dwarf (and an L, T or Y star) is a
    /// Size Y gas giant, as T5 has it; white dwarfs, neutron stars, pulsars and black holes have
    /// fixed masses.
    /// </summary>
    public static double StarSolarMasses(SystemStar star) => StarMass(star);

    /// <summary>
    /// A rough luminosity, in solar luminosities, for comparing the stars of a pair: the mass to
    /// the power 3.5. White dwarfs, brown dwarfs and remnants give none.
    /// </summary>
    // RULES-ASSUMPTION: the rules give no luminosities. The main-sequence mass-luminosity rule is
    // a best guess, poor for giants, but a giant outshines a main-sequence companion either way.
    public static double StarLuminosity(SystemStar star) =>
        star.Kind == StarKind.Star ? Math.Pow(StarMass(star), 3.5) : 0;

    private static double StarMass(SystemStar star)
    {
        switch (star.Kind)
        {
            case StarKind.BrownDwarf:
                return BrownDwarfMass;
            case StarKind.WhiteDwarf:
                return WhiteDwarfMass;
            case StarKind.Remnant:
                return star.Code == "BH" ? BlackHoleMass : NeutronStarMass;
        }
        var row = star.SpectralType is { } type ? SpectralOrder.IndexOf(type) : -1;
        // RULES-ASSUMPTION: L, T and Y are the spectral types of brown dwarfs.
        if (row < 0)
            return BrownDwarfMass;
        var position = row * 10 + (star.SpectralDecimal ?? MissingDecimal);
        return star.Size switch
        {
            "VI" => SubdwarfShare * Interpolate(MainSequenceMasses, position),
            "V" => Interpolate(MainSequenceMasses, position),
            "IV" => Interpolate(SubgiantMasses, position),
            "III" => Interpolate(GiantMasses, position),
            "II" => Interpolate(BrightGiantMasses, position),
            "Ia" => Interpolate(BrightSupergiantMasses, position),
            // RULES-ASSUMPTION: Iab and a plain I use the Ib masses, as the other tables do.
            _ => Interpolate(SupergiantMasses, position),
        };
    }

    private static double BrownDwarfMass =>
        GasGiantJupiterMasses(BrownDwarfSize) / JupiterMassesPerSun;

    // Reads a table between its anchors on a log scale.
    private static double Interpolate(double[] masses, int position)
    {
        if (position >= MassAnchors[^1])
            return masses[^1];
        var index = 0;
        while (MassAnchors[index + 1] <= position)
            index++;
        var share =
            (double)(position - MassAnchors[index]) / (MassAnchors[index + 1] - MassAnchors[index]);
        return Math.Exp(
            Math.Log(masses[index])
                + share * (Math.Log(masses[index + 1]) - Math.Log(masses[index]))
        );
    }

    /// <summary>A gas giant's mass in Jupiter masses, from its Size (20, L, to 32, Y).</summary>
    public static double GasGiantJupiterMasses(int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, SmallestGasGiantSize);
        return GasGiantMasses[Math.Min(size - SmallestGasGiantSize, GasGiantMasses.Length - 1)];
    }

    /// <summary>
    /// A world's mass in Earth masses. A gas giant's comes from its Size. Any other world's is
    /// its density times its diameter cubed, against the Earth's (Size 8): a Size 0 world counts
    /// as half a Size 1 across, and a satellite of a Size 0 world as an eighth. Null for a belt,
    /// and for a world whose Size isn't known.
    /// </summary>
    public static double? WorldEarthMasses(WorldType type, int? size, bool orbitsSizeZero = false)
    {
        if (type == WorldType.AsteroidBelt || size is not { } known)
            return null;
        if (known >= SmallestGasGiantSize)
            return GasGiantJupiterMasses(known) * EarthMassesPerJupiter;
        // RULES-ASSUMPTION (the GM's): a Size 0 world is half a Size 1 across, and a satellite
        // around a Size 0 world a quarter of that.
        var diameter =
            known > 0 ? known
            : orbitsSizeZero ? 0.125
            : 0.5;
        var density = type is WorldType.IceWorld or WorldType.Worldlet ? IcyDensity : 1;
        return density * Math.Pow(diameter / 8, 3);
    }

    /// <summary>The period of an orbit around a star, in days, by Kepler's third law: the
    /// square root of the distance in AU cubed over the total mass in solar masses, in years.</summary>
    public static double StarOrbitDays(double distanceAu, double solarMasses) =>
        DaysPerYear * Math.Sqrt(Math.Pow(distanceAu, 3) / solarMasses);

    /// <summary>The period of a satellite's orbit around its world, in days, from the distance
    /// between their centres in km and their total mass in Earth masses.</summary>
    public static double SatelliteOrbitDays(double distanceKm, double earthMasses) =>
        2
        * Math.PI
        * Math.Sqrt(Math.Pow(distanceKm, 3) / (EarthGravitationalParameter * earthMasses))
        / 86_400;

    /// <summary>
    /// Adds the masses and periods to a system whose worlds are placed and sized. A star group
    /// other than the Primary's orbits the Primary group, and the two groups' masses are added.
    /// A world orbits its group with its satellites, and their masses are added to the group's.
    /// A satellite orbits its world, and the two masses are added. A satellite with no distance,
    /// or around a world with no mass, has no period.
    /// </summary>
    public static StarOrbitData AddPeriods(StarOrbitData system)
    {
        if (!system.Known || system.Groups.Count == 0)
            return system;
        var groups = system
            .Groups.Select(group =>
            {
                var stars = group
                    .Stars.Select(placed =>
                        placed with
                        {
                            SolarMasses = StarSolarMasses(placed.Star),
                        }
                    )
                    .ToList();
                return group with
                {
                    Stars = stars,
                    SolarMasses = stars.Sum(star => star.SolarMasses),
                };
            })
            .ToList();
        var primaryMass = groups[0].Slot == StarSlot.Primary ? groups[0].SolarMasses : 0;

        return system with
        {
            Groups =
            [
                .. groups.Select(group =>
                    group with
                    {
                        PeriodDays = group.DistanceAu is { } au
                            ? StarOrbitDays(au, primaryMass + group.SolarMasses)
                            : null,
                        Worlds = AddWorldPeriods(group.Worlds, group.SolarMasses),
                    }
                ),
            ],
        };
    }

    private static List<PlacedWorld> AddWorldPeriods(
        IReadOnlyList<PlacedWorld> worlds,
        double groupSolarMasses
    )
    {
        // Masses first: a satellite's depends on its world's Size.
        var withMasses = new List<PlacedWorld>(worlds.Count);
        PlacedWorld? world = null;
        foreach (var placed in worlds)
        {
            if (!placed.IsSatellite)
                world = placed;
            var mass = WorldEarthMasses(
                placed.Type,
                placed.Size,
                // A double planet's satellite is the same Size as its world, so it isn't cut
                // down further.
                placed.IsSatellite
                    && !placed.IsDoublePlanet
                    && world?.Size == 0
            );
            withMasses.Add(placed with { EarthMasses = mass });
        }

        var result = new List<PlacedWorld>(worlds.Count);
        for (var index = 0; index < withMasses.Count; index++)
        {
            var placed = withMasses[index];
            if (!placed.IsSatellite)
            {
                world = placed;
                // The world and its satellites, which follow it, orbit the star together.
                var earthMasses = placed.EarthMasses ?? 0;
                for (
                    var next = index + 1;
                    next < withMasses.Count && withMasses[next].IsSatellite;
                    next++
                )
                    earthMasses += withMasses[next].EarthMasses ?? 0;
                result.Add(
                    placed with
                    {
                        PeriodDays = StarOrbitDays(
                            placed.DistanceAu,
                            groupSolarMasses + earthMasses / EarthMassesPerSun
                        ),
                    }
                );
            }
            else
            {
                double? days =
                    placed.SatelliteDistanceKm is { } km && world?.EarthMasses is { } worldMass
                        ? SatelliteOrbitDays(km, worldMass + (placed.EarthMasses ?? 0))
                        : null;
                result.Add(placed with { PeriodDays = days });
            }
        }
        return result;
    }

    /// <summary>
    /// A period as it is shown: hours under 2 days, days under 1,000 days and years from there,
    /// to one decimal place under 100 and whole above ("15.3 hours", "27.3 days", "365 days",
    /// "11.9 years").
    /// </summary>
    public static string PeriodText(double days)
    {
        if (days < 2)
            return Number(days * 24) + " hours";
        if (days < 1000)
            return Number(days) + " days";
        return Number(days / DaysPerYear) + " years";
    }

    /// <summary>A star's mass as it is shown, to three significant figures ("1.01 M☉").</summary>
    public static string SolarMassText(double solarMasses) => Significant(solarMasses) + " M☉";

    /// <summary>A world's mass as it is shown, to three significant figures ("0.42 M⊕",
    /// "318 M⊕").</summary>
    public static string EarthMassText(double earthMasses) => Significant(earthMasses) + " M⊕";

    private static string Number(double value) =>
        Math.Round(value, value < 100 ? 1 : 0, MidpointRounding.AwayFromZero)
            .ToString(value < 100 ? "#,0.0" : "#,0", CultureInfo.InvariantCulture);

    private static string Significant(double value)
    {
        if (value <= 0)
            return "0";
        if (value >= 100)
            return Math.Round(value, MidpointRounding.AwayFromZero)
                .ToString("#,0", CultureInfo.InvariantCulture);
        var decimals = Math.Max(0, 2 - (int)Math.Floor(Math.Log10(value)));
        return Math.Round(value, decimals, MidpointRounding.AwayFromZero)
            .ToString("0." + new string('0', decimals), CultureInfo.InvariantCulture);
    }
}
