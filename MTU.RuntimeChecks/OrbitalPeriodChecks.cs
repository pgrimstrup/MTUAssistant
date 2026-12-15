using MTU.Core;

/// <summary>Masses of stars and worlds, and the orbital periods worked out from them.</summary>
public static class OrbitalPeriodChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        static bool Near(double value, double expected, double tolerance = 0.001) =>
            Math.Abs(value - expected) <= tolerance * Math.Abs(expected);

        static SystemStar Star(string stellar)
        {
            var (stars, known) = SystemDataLookup.ParseStars(stellar);
            if (!known || stars.Count != 1)
                throw new Exception($"Stellar data not recognised: {stellar}");
            return stars[0];
        }

        static double Mass(string stellar) => OrbitalPeriods.StarSolarMasses(Star(stellar));

        // Stars: the table's anchors, and reading between them.
        Check(Near(Mass("G0 V"), 1.06) && Near(Mass("G5 V"), 0.93), "G0 V and G5 V anchors");
        Check(Mass("G2 V") is > 0.98 and < 1.03, "The Sun, G2 V, is about one solar mass");
        Check(
            Near(Mass("O5 V"), 40) && Near(Mass("M5 V"), 0.16) && Near(Mass("M9 V"), 0.08),
            "Main sequence anchors from O5 to M9"
        );
        Check(
            Mass("G2 V") < Mass("G0 V") && Mass("G2 V") > Mass("G5 V"),
            "A decimal between anchors is read between them"
        );
        var mainSequence = "OBAFGKM"
            .SelectMany(type => Enumerable.Range(0, 10).Select(digit => Mass($"{type}{digit} V")))
            .ToList();
        Check(
            mainSequence.Zip(mainSequence.Skip(1)).All(pair => pair.First > pair.Second),
            "Main sequence masses fall from O0 to M9"
        );
        Check(Near(Mass("G2 VI"), 0.8 * Mass("G2 V")), "A subdwarf is 0.8 of the main sequence");
        Check(
            Near(Mass("M2 IAB"), Mass("M2 IB")) && Near(Mass("M2 I"), Mass("M2 IB")),
            "Iab and a plain I use the Ib masses"
        );
        Check(Near(Mass("M2 IV"), Mass("M2 V")), "An M IV star uses the M V mass");
        Check(Near(Mass("G V"), Mass("G5 V")), "A star with no decimal is read as a 5");
        Check(
            Mass("K2 III") > Mass("K2 V")
                && Mass("K2 II") > Mass("K2 III")
                && Mass("K2 IA") > Mass("K2 IB")
                && Mass("K2 IB") > Mass("K2 II"),
            "Larger sizes are more massive"
        );

        // Brown dwarfs, white dwarfs and remnants.
        var brownDwarf = 12 / OrbitalPeriods.JupiterMassesPerSun;
        Check(Near(Mass("BD"), brownDwarf), "A brown dwarf is a Size Y gas giant: 12 Jupiters");
        Check(Near(Mass("L5 V"), brownDwarf), "An L star is a brown dwarf");
        Check(
            Mass("D") == 0.6 && Mass("DB") == 0.6 && Mass("A0 D") == 0.6,
            "A white dwarf is 0.6 solar masses, whatever its type"
        );
        Check(
            Mass("NS") == 1.4 && Mass("PSR") == 1.4 && Mass("BH") == 10,
            "Neutron stars, pulsars and black holes"
        );

        // Gas giants.
        double Giant(int size) => OrbitalPeriods.GasGiantJupiterMasses(size);
        Check(
            Near(Giant(21) * OrbitalPeriods.EarthMassesPerJupiter, 17.16, 0.01)
                && Near(Giant(25) * OrbitalPeriods.EarthMassesPerJupiter, 95.0, 0.01)
                && Giant(27) == 1,
            "M is Neptune, R Saturn and T Jupiter"
        );
        Check(
            Giant(28) == 2 && Giant(29) == 4 && Giant(30) == 6 && Giant(31) == 8 && Giant(32) == 12,
            "U to X are 2 to 8 Jupiters, Y is 12"
        );
        Check(
            Enumerable.Range(20, 12).All(size => Giant(size) < Giant(size + 1)),
            "Gas giants grow heavier with Size"
        );

        // Other worlds.
        double? World(WorldType type, int? size, bool orbitsSizeZero = false) =>
            OrbitalPeriods.WorldEarthMasses(type, size, orbitsSizeZero);
        Check(
            World(WorldType.Hospitable, 8) == 1 && World(WorldType.MainWorld, 8) == 1,
            "A Size 8 world is the Earth's mass"
        );
        Check(World(WorldType.IceWorld, 8) == 0.5, "An Ice World is half as dense");
        Check(World(WorldType.Worldlet, 2) == 0.5 / 64, "A Worldlet is half as dense");
        Check(Near(World(WorldType.BigWorld, 4)!.Value, 0.125), "Mass goes with Size cubed");
        Check(
            Near(World(WorldType.InnerWorld, 0)!.Value, Math.Pow(0.5 / 8, 3)),
            "A Size 0 world is half a Size 1 across"
        );
        Check(
            Near(World(WorldType.Worldlet, 0, true)!.Value, 0.5 * Math.Pow(0.125 / 8, 3)),
            "A satellite of a Size 0 world is an eighth of a Size 1 across"
        );
        Check(
            World(WorldType.LargeGasGiant, 27) == OrbitalPeriods.EarthMassesPerJupiter,
            "A Size T gas giant is Jupiter's mass"
        );
        Check(
            World(WorldType.AsteroidBelt, 0) is null && World(WorldType.MainWorld, null) is null,
            "A belt, or a world with no Size, has no mass"
        );

        // Kepler.
        Check(OrbitalPeriods.StarOrbitDays(1, 1) == 365.25, "1 AU around one solar mass is a year");
        Check(
            Near(OrbitalPeriods.StarOrbitDays(5.2, 1) / 365.25, 11.86, 0.002),
            "Jupiter's distance is about 11.9 years"
        );
        Check(
            Near(OrbitalPeriods.StarOrbitDays(1, 4), 365.25 / 2),
            "Four times the mass halves the period"
        );
        Check(
            Near(OrbitalPeriods.SatelliteOrbitDays(384_400, 1.0123), 27.32, 0.002),
            "Luna's orbit is 27.3 days"
        );
        Check(
            Near(OrbitalPeriods.SatelliteOrbitDays(400_000, 1.0123), 29.0, 0.01),
            "T5's Luna, orbit Ell around a Size 8 world, is about 29 days"
        );

        // Text.
        Check(OrbitalPeriods.PeriodText(0.5) == "12.0 hours", "Hours under two days");
        Check(OrbitalPeriods.PeriodText(27.32) == "27.3 days", "Days with a decimal under 100");
        Check(OrbitalPeriods.PeriodText(365.25) == "365 days", "Whole days from 100");
        Check(OrbitalPeriods.PeriodText(4331) == "11.9 years", "Years from 1,000 days");
        Check(OrbitalPeriods.PeriodText(365.25 * 250) == "250 years", "Whole years from 100");
        Check(OrbitalPeriods.SolarMassText(1.006) == "1.01 M☉", "Solar masses to 3 figures");
        Check(OrbitalPeriods.EarthMassText(317.83) == "318 M⊕", "Earth masses, whole from 100");
        Check(OrbitalPeriods.EarthMassText(0.03017) == "0.0302 M⊕", "Small masses to 3 figures");
        Check(OrbitalPeriods.EarthMassText(17.16) == "17.2 M⊕", "Tens to one decimal place");

        // A whole system: Regina.
        var regina = WorldPlacement.Describe(
            new SelectedWorld(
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
            )
        );
        var primary = regina.Groups[0];
        Check(
            primary.PeriodDays is null && Near(primary.SolarMasses, Mass("F7 V")),
            "The Primary group has a mass and no period"
        );
        Check(
            regina
                .Groups.Skip(1)
                .All(group =>
                    group.PeriodDays is { } days
                    && Near(
                        days,
                        OrbitalPeriods.StarOrbitDays(
                            group.DistanceAu!.Value,
                            primary.SolarMasses + group.SolarMasses
                        )
                    )
                ),
            "Other groups orbit the Primary with both groups' masses"
        );
        Check(
            regina.Groups.SelectMany(group => group.Stars).All(star => star.SolarMasses > 0),
            "Every star has a mass"
        );
        foreach (var group in regina.Groups)
        {
            var planets = group.Worlds.Where(world => !world.IsSatellite).ToList();
            Check(
                planets.All(world => world.PeriodDays > 0)
                    && planets
                        .Zip(planets.Skip(1))
                        .All(pair => pair.First.PeriodDays < pair.Second.PeriodDays),
                $"Group {group.Name}: every world has a year, longer further out"
            );
            Check(
                group
                    .Worlds.Where(world => world.IsSatellite)
                    .All(world => world.PeriodDays > 0 && world.EarthMasses > 0),
                $"Group {group.Name}: every satellite has a mass and an orbit period"
            );
        }
        var reginaItself = regina
            .Groups.SelectMany(group => group.Worlds)
            .Single(world => world.IsMainWorld);
        Check(
            reginaItself.IsSatellite && reginaItself.EarthMasses == Math.Pow(7.0 / 8, 3),
            "Regina is a Size 7 satellite: (7/8)³ of the Earth's mass"
        );

        // A binary pair adds its masses.
        var pair = WorldPlacement.Describe(
            new SelectedWorld(
                "Pair",
                "Spinward Marches",
                "0101",
                "X000000-0",
                "000",
                "1",
                "G2 V G5 V",
                "",
                "",
                null,
                "Spin"
            )
        );
        Check(
            pair.Groups.Count == 1 && Near(pair.Groups[0].SolarMasses, Mass("G2 V") + Mass("G5 V")),
            "A Primary pair's mass is both stars'"
        );

        // Around a Size 0 world: a double planet's satellite is the world's twin, any other an
        // eighth of a Size 1 across.
        var (sun, _) = SystemDataLookup.ParseStars("G2 V");
        PlacedWorld Worldlet(bool satellite, bool twin) =>
            new(WorldType.Worldlet, 4, 1.6)
            {
                Size = 0,
                IsSatellite = satellite,
                IsDoublePlanet = twin,
                Band = satellite ? SatelliteBand.Close : null,
                SatelliteDistanceKm = satellite ? 5_000 : null,
            };
        var tiny = OrbitalPeriods
            .AddPeriods(
                new StarOrbitData(
                    true,
                    [
                        new StarGroup(
                            "A",
                            StarSlot.Primary,
                            null,
                            null,
                            [new PlacedStar(sun[0], StarSlot.Primary)]
                        )
                        {
                            Worlds =
                            [
                                Worldlet(false, false),
                                Worldlet(true, true),
                                Worldlet(true, false),
                            ],
                        },
                    ],
                    []
                )
            )
            .Groups[0]
            .Worlds;
        Check(
            tiny[1].EarthMasses == tiny[0].EarthMasses
                && Near(tiny[2].EarthMasses!.Value, tiny[0].EarthMasses!.Value / 64),
            "A Size 0 world's double planet twin has its mass; other satellites a 64th of it"
        );

        Console.WriteLine(
            "Orbital periods: star masses by type and size, brown dwarfs and remnants, gas giant and world masses, Kepler periods around stars and worlds, text, and a whole system passed."
        );
    }
}
