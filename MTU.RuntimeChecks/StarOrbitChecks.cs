using MTU.Core;

/// <summary>Star slots and orbits: the rules and examples in "Stars and Orbits.md".</summary>
public static class StarOrbitChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        // Each star's slot, in source order, written as the slot names; "-" is a Distant star.
        static string Slots(string stellar)
        {
            var (stars, known) = SystemDataLookup.ParseStars(stellar);
            if (!known)
                throw new Exception($"Stellar data not recognised: {stellar}");
            return string.Join(
                ", ",
                StarOrbits.Allocate(stars).Select(slot => slot?.ToString() ?? "-")
            );
        }

        // The worked examples.
        Check(
            Slots("A1 V M5 V A2 V M2 V M1 V M1 V")
                == "Primary, PrimaryCompanion, Near, NearCompanion, Far, FarCompanion",
            "Castor: three pairs, Primary, Near and Far"
        );
        Check(Slots("F7 V BD M3 V") == "Primary, Close, Near", "Regina: Primary, Close, Near");
        Check(Slots("M1 V M1 V") == "Primary, PrimaryCompanion", "Thetis: a Primary pair");
        Check(Slots("M4 III M0 V") == "Primary, Near", "Caledonia: a giant closes Close");
        Check(
            Slots("M3 V M8 V M6 V M0 V") == "Primary, PrimaryCompanion, Near, NearCompanion",
            "Lima: a Primary pair and a Near pair"
        );
        Check(
            Slots("G8 III G1 III M1 V M5 V") == "Primary, PrimaryCompanion, Near, NearCompanion",
            "Capella: a giant pair sends the smaller third star to Near"
        );

        // The second star.
        Check(Slots("G2 V") == "Primary", "One star is the Primary");
        Check(Slots("G2 V M1 VI") == "Primary, Close", "A smaller second star goes to Close");
        Check(Slots("G2 V BD") == "Primary, Close", "A brown dwarf is smaller than size VI");
        Check(Slots("M1 VI BD") == "Primary, Close", "A brown dwarf is smaller than a subdwarf");
        Check(
            Slots("M1 V K0 IV") == "Primary, Near",
            "A larger second star goes to Near, skipping the slots before it"
        );
        Check(Slots("BD M1 V") == "Primary, Near", "Any star is larger than a brown dwarf");
        Check(Slots("BD BD") == "Primary, PrimaryCompanion", "Two brown dwarfs are the same size");
        Check(
            Slots("M2 IA K1 IB") == "Primary, PrimaryCompanion"
                && Slots("M2 I K1 IA") == "Primary, PrimaryCompanion"
                && Slots("M2 IB K1 IAB") == "Primary, PrimaryCompanion",
            "I, Ia, Ib and Iab are the same size rank"
        );
        Check(
            Slots("D M1 V") == "Primary, Close",
            "The second star of a white dwarf Primary goes to Close"
        );

        // A giant Primary: Close and Close Companion are open to white dwarfs only.
        Check(
            Slots("K2 III M1 V") == "Primary, Near"
                && Slots("K2 II M1 V") == "Primary, Near"
                && Slots("K2 IB M1 V") == "Primary, Near"
                && Slots("K2 IV M1 V") == "Primary, Close",
            "A Primary of size III or larger closes Close; size IV does not"
        );
        Check(Slots("K2 III BD") == "Primary, Near", "A giant closes Close to brown dwarfs too");
        Check(
            Slots("K2 III D") == "Primary, Close"
                && Slots("K2 III D D") == "Primary, Close, CloseCompanion",
            "White dwarfs can still take Close and Close Companion beside a giant"
        );
        Check(
            Slots("K2 III D M1 V") == "Primary, Close, Near",
            "A star after a white dwarf in Close goes to Near"
        );

        // The third star when the Primary has a companion.
        Check(
            Slots("G2 V G5 V M1 VI") == "Primary, PrimaryCompanion, Close",
            "A smaller third star goes to Close"
        );
        Check(
            Slots("G2 V G5 V K1 V") == "Primary, PrimaryCompanion, Near"
                && Slots("G2 V G5 V K1 IV") == "Primary, PrimaryCompanion, Near",
            "A third star of the same or a larger size goes to Near"
        );
        Check(
            Slots("D D M1 V") == "Primary, PrimaryCompanion, Close",
            "The third star of a white dwarf pair goes to Close"
        );

        // Later stars.
        Check(
            Slots("G2 V M1 VI BD") == "Primary, Close, CloseCompanion"
                && Slots("G2 V M1 VI M3 VI") == "Primary, Close, CloseCompanion",
            "A star the same size as the one before it, or smaller, is its companion"
        );
        Check(
            Slots("G2 V M1 VI M3 V") == "Primary, Close, Near",
            "A star larger than the one before it skips the Companion slot"
        );
        Check(
            Slots("G2 V M1 VI BD M3 V") == "Primary, Close, CloseCompanion, Near"
                && Slots("G2 V M1 VI BD M3 V M4 V M5 V")
                    == "Primary, Close, CloseCompanion, Near, NearCompanion, Far",
            "After a Companion slot comes the next slot in order"
        );

        // White dwarfs.
        Check(
            Slots("G2 V D") == "Primary, Close"
                && Slots("G2 V G5 V D") == "Primary, PrimaryCompanion, Close",
            "A white dwarf skips Companion slots"
        );
        Check(
            Slots("D D") == "Primary, PrimaryCompanion"
                && Slots("G2 V D D") == "Primary, Close, CloseCompanion"
                && Slots("G2 V D D D") == "Primary, Close, CloseCompanion, Near",
            "A white dwarf after a white dwarf takes the next slot, Companion or not"
        );
        Check(
            Slots("G2 V D M1 V") == "Primary, Close, Near"
                && Slots("G2 V M1 V D M1 V") == "Primary, PrimaryCompanion, Close, Near",
            "A star is never the companion of a white dwarf"
        );
        Check(
            Slots("G2 V M1 VI D") == "Primary, Close, Near",
            "A white dwarf is never the companion of a star"
        );
        Check(
            Slots("G2 V DA M1 D K3 VII") == "Primary, Close, CloseCompanion, Near",
            "Every way of writing a white dwarf is a white dwarf"
        );
        Check(
            Slots("G2 V BH") == "Primary, Close"
                && Slots("G2 V NS PSR") == "Primary, Close, CloseCompanion"
                && Slots("BH M1 V") == "Primary, Close",
            "Black holes, neutron stars and pulsars follow the white dwarf rules"
        );

        // Running out of slots.
        Check(
            Slots("M1 VI M1 V M1 IV M1 III M1 II") == "Primary, Near, Far, -, -",
            "Stars after the last slot are Distant"
        );
        Check(
            Slots("G2 V D D D D D D D D D")
                == "Primary, Close, CloseCompanion, Near, NearCompanion, Far, FarCompanion, -, -, -",
            "A skipped slot stays empty and at most eight stars are placed"
        );
        Check(
            Slots("G2 V G5 V M1 VI BD M1 V M2 V M3 V M4 V")
                == "Primary, PrimaryCompanion, Close, CloseCompanion, Near, NearCompanion, Far, FarCompanion",
            "Eight stars can fill all eight slots"
        );

        // Orbits and distances.
        Check(
            Enumerable
                .Range(0, 21)
                .Select(StarOrbits.OrbitDistanceAu)
                .SequenceEqual([
                    0.2,
                    0.4,
                    0.7,
                    1.0,
                    1.6,
                    2.8,
                    5.2,
                    10,
                    20,
                    40,
                    77,
                    154,
                    308,
                    615,
                    1230,
                    2500,
                    4900,
                    9800,
                    19500,
                    39500,
                    78700,
                ]),
            "Orbits 0 to 20 have the distances of the orbital distance table"
        );
        static bool OutOfRange(int orbit)
        {
            try
            {
                StarOrbits.OrbitDistanceAu(orbit);
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return true;
            }
        }
        Check(OutOfRange(-1) && OutOfRange(21), "There are no orbits below 0 or above 20");

        static Func<int> Dice(params int[] rolls)
        {
            var queue = new Queue<int>(rolls);
            return queue.Dequeue;
        }
        var castor = SystemDataLookup.ParseStars("A1 V M5 V A2 V M2 V M1 V M1 V").Stars;
        var lowest = StarOrbits.Place(castor, Dice(1, 1, 1));
        var highest = StarOrbits.Place(castor, Dice(6, 6, 6));
        Check(
            lowest.Groups.Select(group => group.Orbit).SequenceEqual(new int?[] { null, 6, 12 })
                && highest
                    .Groups.Select(group => group.Orbit)
                    .SequenceEqual(new int?[] { null, 11, 17 }),
            "Near is orbit 6 to 11 and Far is orbit 12 to 17; the Primary has no orbit"
        );
        var regina = SystemDataLookup.ParseStars("F7 V BD M3 V").Stars;
        Check(
            StarOrbits.Place(regina, Dice(1, 1, 1)).Groups[1] is { Orbit: 0, DistanceAu: 0.2 }
                && StarOrbits.Place(regina, Dice(6, 1, 1)).Groups[1]
                    is { Orbit: 5, DistanceAu: 2.8 },
            "Close is orbit 0 to 5"
        );
        Check(
            StarOrbits.Place(regina, Dice(2, 3, 4)).Groups[2] is { Orbit: 8, DistanceAu: 20 },
            "The Near roll is the second die even when Close is rolled first"
        );
        Check(
            StarOrbits
                .Place(SystemDataLookup.ParseStars("M4 III M0 V").Stars, Dice(2, 3, 4))
                .Groups[1]
                is { Slot: StarSlot.Near, Orbit: 8 },
            "The Near roll is the second die even when Close is empty"
        );

        // Names and grouping.
        Check(
            lowest.Groups.Select(group => group.Name).SequenceEqual(["AB", "CD", "EF"])
                && lowest
                    .Groups.Select(group => group.Slot)
                    .SequenceEqual([StarSlot.Primary, StarSlot.Near, StarSlot.Far])
                && lowest.Groups.All(group => group.Stars.Count == 2)
                && lowest.Distant.Count == 0,
            "Pairs are named with both stars' letters"
        );
        var mixed = StarOrbits.Place(
            SystemDataLookup.ParseStars("G2 V M1 VI BD M3 V").Stars,
            Dice(3, 3, 3)
        );
        Check(
            mixed.Groups.Select(group => group.Name).SequenceEqual(["A", "BC", "D"])
                && mixed
                    .Groups[1]
                    .Stars.Select(star => star.Slot)
                    .SequenceEqual([StarSlot.Close, StarSlot.CloseCompanion])
                && mixed
                    .Groups[1]
                    .Stars.Select(star => star.Star.Code)
                    .SequenceEqual(["M1 VI", "BD"]),
            "A single star has one letter and a pair lists its star, then the companion"
        );
        var crowded = StarOrbits.Place(
            SystemDataLookup.ParseStars("M1 VI M1 V M1 IV M1 III M1 II").Stars,
            Dice(1, 1, 1)
        );
        Check(
            crowded.Known
                && crowded.Groups.Select(group => group.Name).SequenceEqual(["A", "B", "C"])
                && crowded.Distant.Select(star => star.Designation).SequenceEqual(["D", "E"]),
            "Distant stars keep their letters and are listed apart"
        );

        // The parts of a classification the table shows.
        var parts = SystemDataLookup.ParseStars("F7 V BD D DA M2 IA K1 I G5 III BH").Stars;
        Check(
            parts[0]
                is {
                    Kind: StarKind.Star,
                    SpectralType: 'F',
                    Description: "Yellow-white Main Sequence",
                    SpectralDecimal: 7,
                    Size: "V"
                }
                && parts[1]
                    is {
                        Kind: StarKind.BrownDwarf,
                        SpectralType: null,
                        Description: "Brown Dwarf",
                        SpectralDecimal: null,
                        Size: null
                    }
                && parts[2] is { Kind: StarKind.WhiteDwarf, SpectralType: null, Size: null }
                && parts[3]
                    is { Kind: StarKind.WhiteDwarf, SpectralType: 'A', Description: "White Dwarf" }
                && parts[4] is { SpectralType: 'M', SpectralDecimal: 2, Size: "Ia" }
                && parts[5] is { Size: "I", Description: "Orange Supergiant" }
                && parts[6] is { Size: "III", SpectralDecimal: 5 }
                && parts[7] is { Kind: StarKind.Remnant, Description: "Black Hole", Size: null },
            "Kind, spectral type, decimal and size"
        );

        Check(
            parts
                .Select(star => star.Code)
                .SequenceEqual(["F7 V", "BD", "D", "DA", "M2 Ia", "K1 I", "G5 III", "BH"])
                && SystemDataLookup
                    .ParseStars("g2v m1 ib k0 iab")
                    .Stars.Select(star => star.Code)
                    .SequenceEqual(["G2 V", "M1 Ib", "K0 Iab"]),
            "A star's code is written the usual way, whatever the case or spacing of the data"
        );

        // A star is described by its colour and the name of its size. The names are the GM's,
        // and the System Data panel and the Stars and Orbits dialog both show this description.
        static string Description(string stellar) =>
            SystemDataLookup.ParseStars(stellar).Stars[0].Description;
        Check(
            Description("M2 IA") == "Red Bright Supergiant"
                && Description("M2 IAB") == "Red Intermediate Supergiant"
                && Description("M2 IB") == "Red Supergiant"
                && Description("M2 I") == "Red Supergiant"
                && Description("M2 II") == "Red Bright Giant"
                && Description("M2 III") == "Red Giant"
                && Description("M2 IV") == "Red Subgiant"
                && Description("M2 V") == "Red Main Sequence"
                && Description("M2 VI") == "Red Subdwarf",
            "Every size from Ia to VI has its name"
        );
        Check(
            Description("O5 V") == "Blue Main Sequence"
                && Description("B5 V") == "Blue-white Main Sequence"
                && Description("A5 V") == "White Main Sequence"
                && Description("F5 V") == "Yellow-white Main Sequence"
                && Description("G5 V") == "Yellow Main Sequence"
                && Description("K5 V") == "Orange Main Sequence",
            "Every spectral type has its colour"
        );
        Check(
            Description("BD") == "Brown Dwarf"
                && Description("D") == "White Dwarf"
                && Description("DA") == "White Dwarf"
                && Description("M2 D") == "Red White Dwarf"
                && Description("M2 VII") == "Red White Dwarf"
                && Description("BH") == "Black Hole"
                && Description("NS") == "Neutron Star"
                && Description("PSR") == "Pulsar",
            "Brown dwarfs, white dwarfs and remnants are named for what they are"
        );

        // A system's orbits come from its sector and hex, and never change. The dice for these
        // systems were worked out separately in Node, like the pinned values in
        // SeededRandomChecks, so they must not be edited to make a change pass.
        var pinned = StarOrbits.Describe("Spin", "1910", "F7 V BD M3 V");
        Check(
            pinned.Known
                && pinned.Groups.Count == 3
                && pinned.Groups[0]
                    is { Name: "A", Slot: StarSlot.Primary, Orbit: null, DistanceAu: null }
                && pinned.Groups[1]
                    is { Name: "B", Slot: StarSlot.Close, Orbit: 4, DistanceAu: 1.6 }
                && pinned.Groups[2]
                    is { Name: "C", Slot: StarSlot.Near, Orbit: 10, DistanceAu: 77 },
            "Regina's stars are pinned: B in Close orbit 4, C in Near orbit 10"
        );
        var pinnedPairs = StarOrbits.Describe("Solo", "2339", "A1 V M5 V A2 V M2 V M1 V M1 V");
        Check(
            pinnedPairs.Groups[1] is { Name: "CD", Orbit: 10, DistanceAu: 77 }
                && pinnedPairs.Groups[2] is { Name: "EF", Orbit: 12, DistanceAu: 308 },
            "Castor's stars are pinned: CD in Near orbit 10, EF in Far orbit 12"
        );
        static string Summary(StarOrbitData data) =>
            string.Join(
                "; ",
                data.Groups.Select(group => $"{group.Name} {group.Slot} {group.Orbit}")
            );
        Check(
            Summary(StarOrbits.Describe("Spin", "1910", "F7 V BD M3 V"))
                == Summary(StarOrbits.Describe(" spin ", "1910", "F7 V BD M3 V")),
            "The same system gives the same orbits, whatever the case of the sector"
        );
        Check(
            StarOrbits
                .Describe(
                    new SelectedWorld(
                        "Regina",
                        "Spinward Marches",
                        "1910",
                        "A788899-C",
                        "703",
                        "8",
                        "F7 V BD M3 V",
                        "",
                        "Im",
                        null,
                        "Spin"
                    )
                )
                .Groups[1]
                .Orbit == 4,
            "A selected world is seeded by its sector abbreviation and hex"
        );
        var orbits = new HashSet<(StarSlot, int)>();
        for (var hex = 101; hex <= 140; hex++)
        {
            var data = StarOrbits.Describe(
                "Spin",
                hex.ToString("0000"),
                "G2 V M1 VI M3 V M4 V M5 V M6 V"
            );
            foreach (var group in data.Groups.Skip(1))
            {
                Check(
                    group.Slot switch
                    {
                        StarSlot.Close => group.Orbit is >= 0 and <= 5,
                        StarSlot.Near => group.Orbit is >= 6 and <= 11,
                        _ => group.Orbit is >= 12 and <= 17,
                    },
                    "Every orbit is inside its band"
                );
                orbits.Add((group.Slot, group.Orbit!.Value));
            }
        }
        Check(orbits.Count > 12, "Different systems get different orbits");

        // Missing or unrecognised stellar data places nothing.
        foreach (var value in new[] { "", "  ", "?", "F7 V unknown", "MS6+" })
            Check(
                StarOrbits.Describe("Spin", "1910", value)
                    is { Known: false, Groups.Count: 0, Distant.Count: 0 },
                "Unknown stellar data places no stars"
            );

        Console.WriteLine(
            "Star orbits: the worked examples, second, third and later stars, giants, white dwarfs, Distant stars, orbit bands and distances, names, star details and descriptions, and pinned systems passed."
        );
    }
}
