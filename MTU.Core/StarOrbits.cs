namespace MTU.Core;

/// <summary>The eight places a star can take in a system, in the order they are filled.</summary>
public enum StarSlot
{
    Primary,
    PrimaryCompanion,
    Close,
    CloseCompanion,
    Near,
    NearCompanion,
    Far,
    FarCompanion,
}

/// <summary>A star and the slot it was given.</summary>
public sealed record PlacedStar(SystemStar Star, StarSlot Slot)
{
    /// <summary>The star's mass in solar masses, set by <see cref="OrbitalPeriods"/>.</summary>
    public double SolarMasses { get; init; }
}

/// <summary>
/// The star in the Primary, Close, Near or Far slot, with its companion when it has one. The name
/// is the letters of its stars ("A", or "BC" for a binary pair). The Primary group has no orbit;
/// the others orbit the Primary at <see cref="Orbit"/>, <see cref="DistanceAu"/> AU away.
/// </summary>
public sealed record StarGroup(
    string Name,
    StarSlot Slot,
    int? Orbit,
    double? DistanceAu,
    IReadOnlyList<PlacedStar> Stars
)
{
    /// <summary>The orbit of the group's habitable zone, set when worlds are placed.</summary>
    public int? HabitableZone { get; init; }

    /// <summary>The worlds that orbit this group, innermost first. Empty until
    /// <see cref="WorldPlacement"/> places them.</summary>
    public IReadOnlyList<PlacedWorld> Worlds { get; init; } = [];

    /// <summary>The mass of the group's stars together, in solar masses, set by
    /// <see cref="OrbitalPeriods"/>.</summary>
    public double SolarMasses { get; init; }

    /// <summary>How long the group takes to orbit the Primary group, in days, set by
    /// <see cref="OrbitalPeriods"/>. Null for the Primary group.</summary>
    public double? PeriodDays { get; init; }
}

/// <summary>
/// Where a system's stars are. Known is false, with nothing placed, when the stellar data is
/// missing or unrecognised. Distant stars are the ones left over when the slots ran out.
/// </summary>
public sealed record StarOrbitData(
    bool Known,
    IReadOnlyList<StarGroup> Groups,
    IReadOnlyList<SystemStar> Distant
)
{
    /// <summary>True when the number of other worlds was rolled (2D), because the data has no
    /// usable W or PBG to work it out from.</summary>
    public bool OtherWorldsRolled { get; init; }

    /// <summary>True when PBG doesn't give the number of gas giants, so none were placed.</summary>
    public bool GasGiantsUnknown { get; init; }

    /// <summary>True when PBG doesn't give the number of belts, so none were placed.</summary>
    public bool BeltsUnknown { get; init; }

    /// <summary>Worlds left out because no star had a free orbit for them.</summary>
    public int UnplacedWorlds { get; init; }
}

/// <summary>
/// Places a system's stars in the Primary, Close, Near and Far slots and gives the Close, Near and
/// Far stars an orbit around the Primary. The rules are the GM's own, written up in
/// "Stars and Orbits.md"; ARCHITECTURE.md (Stars and Orbits) has the detail.
/// </summary>
public static class StarOrbits
{
    /// <summary>
    /// The <see cref="SeededRandom"/> label for star orbits. Changing it, or the number or order
    /// of the rolls in <see cref="Place"/>, moves the stars of every system.
    /// </summary>
    public const string SeedLabel = "star-orbits";

    public const int FirstOrbit = 0;

    /// <summary>The last orbit of the orbital distance table.</summary>
    public const int LastOrbit = 20;

    // The orbital distance table: the AU of orbits 0 to 20.
    private static readonly double[] OrbitAu =
    [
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
    ];

    private const int GiantRank = 4;

    /// <summary>True for a star of size III or larger. A giant Primary closes the Close slots to
    /// other stars.</summary>
    public static bool IsGiant(SystemStar star) =>
        star.Kind == StarKind.Star && SizeRank(star) >= GiantRank;

    public static StarOrbitData Describe(SelectedWorld world) =>
        Describe(world.SectorAbbreviation, world.Hex, world.Stellar);

    /// <summary>The same system always gets the same orbits: the dice are seeded from the sector
    /// abbreviation and hex.</summary>
    public static StarOrbitData Describe(string sectorAbbreviation, string hex, string stellar)
    {
        var (stars, known) = SystemDataLookup.ParseStars(stellar);
        if (!known)
            return new StarOrbitData(false, [], []);
        return Place(stars, SeededRandom.ForSystem(sectorAbbreviation, hex, SeedLabel).D6);
    }

    /// <summary>
    /// Allocates the stars and rolls the orbits. It always rolls three dice, for Close, Near and
    /// Far in that order, whether or not the slot is filled, so one star's orbit doesn't depend on
    /// which other stars the system has.
    /// </summary>
    public static StarOrbitData Place(IReadOnlyList<SystemStar> stars, Func<int> d6)
    {
        var slots = Allocate(stars);
        // Close: orbits 0 to 5 (1D-1). Near: 6 to 11 (1D+5). Far: 12 to 17 (1D+11).
        var closeOrbit = d6() - 1;
        var nearOrbit = d6() + 5;
        var farOrbit = d6() + 11;

        var groups = new List<StarGroup>();
        foreach (
            var slot in (StarSlot[])[StarSlot.Primary, StarSlot.Close, StarSlot.Near, StarSlot.Far]
        )
        {
            var members = stars
                .Select((star, index) => (star, slot: slots[index]))
                .Where(item => item.slot == slot || item.slot == slot + 1)
                .Select(item => new PlacedStar(item.star, item.slot!.Value))
                .ToList();
            if (members.Count == 0)
                continue;
            int? orbit = slot switch
            {
                StarSlot.Close => closeOrbit,
                StarSlot.Near => nearOrbit,
                StarSlot.Far => farOrbit,
                _ => null,
            };
            groups.Add(
                new StarGroup(
                    string.Concat(members.Select(member => member.Star.Designation)),
                    slot,
                    orbit,
                    orbit is { } number ? OrbitDistanceAu(number) : null,
                    members
                )
            );
        }
        return new StarOrbitData(
            true,
            groups,
            [.. stars.Where((_, index) => slots[index] is null)]
        );
    }

    /// <summary>
    /// The slot of each star, in the order given. Null is a Distant star: one that came after the
    /// slots ran out. A skipped slot stays empty.
    /// </summary>
    public static IReadOnlyList<StarSlot?> Allocate(IReadOnlyList<SystemStar> stars)
    {
        var slots = new StarSlot?[stars.Count];
        if (stars.Count == 0)
            return slots;

        var primary = stars[0];
        slots[0] = StarSlot.Primary;
        // A giant Primary (size III or larger) closes Close and Close Companion to everything but
        // white dwarfs: what would go to Close goes to Near.
        var closeClosed = IsGiant(primary);
        // The next slot in order. Slots before it are filled or skipped for good.
        var next = (int)StarSlot.PrimaryCompanion;

        for (var index = 1; index < stars.Count; index++)
        {
            if (next > (int)StarSlot.FarCompanion)
                break;
            var star = stars[index];
            var previous = stars[index - 1];
            int target;
            if (IsWhiteDwarf(star))
            {
                // A white dwarf is a companion only of another white dwarf.
                target = IsWhiteDwarf(previous) ? next : NextMainSlot(next);
            }
            else
            {
                if (index == 1)
                    target =
                        IsWhiteDwarf(primary) ? (int)StarSlot.Close
                        : SizeRank(star) == SizeRank(primary) ? (int)StarSlot.PrimaryCompanion
                        : SizeRank(star) < SizeRank(primary) ? (int)StarSlot.Close
                        : (int)StarSlot.Near;
                else if (index == 2 && slots[1] == StarSlot.PrimaryCompanion)
                    target =
                        IsWhiteDwarf(primary) || SizeRank(star) < SizeRank(primary)
                            ? (int)StarSlot.Close
                            : (int)StarSlot.Near;
                else if (IsWhiteDwarf(previous))
                    target = NextMainSlot(next);
                else if (IsCompanionSlot(next))
                    // A companion is the same size as its star, or smaller.
                    target = SizeRank(star) <= SizeRank(previous) ? next : next + 1;
                else
                    target = next;

                if (closeClosed && target is (int)StarSlot.Close or (int)StarSlot.CloseCompanion)
                    target = (int)StarSlot.Near;
            }
            if (target > (int)StarSlot.FarCompanion)
                break;
            slots[index] = (StarSlot)target;
            next = target + 1;
        }
        return slots;
    }

    /// <summary>The distance of an orbit in AU, from T5's orbital distance table: orbit 0 is 0.2
    /// AU, orbit 3 is 1 AU and orbit 20 is 78,700 AU.</summary>
    public static double OrbitDistanceAu(int orbit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(orbit, FirstOrbit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(orbit, LastOrbit);
        return OrbitAu[orbit];
    }

    /// <summary>A distance in AU as it is shown: to one decimal place under 10 AU, and whole
    /// above ("0.2 AU", "1.0 AU", "39,500 AU").</summary>
    public static string DistanceText(double au) =>
        au.ToString(au < 10 ? "0.0" : "#,0", System.Globalization.CultureInfo.InvariantCulture)
        + " AU";

    /// <summary>
    /// How stars compare in size: I, Ia, Ib and Iab are the largest and equal, then II, III, IV, V
    /// and VI, with brown dwarfs smallest. White dwarfs and remnants have no rank (-1): the rules
    /// never compare them by size.
    /// </summary>
    public static int SizeRank(SystemStar star) =>
        star.Kind switch
        {
            StarKind.BrownDwarf => 0,
            StarKind.Star => star.Size switch
            {
                "VI" => 1,
                "V" => 2,
                "IV" => 3,
                "III" => GiantRank,
                "II" => 5,
                _ => 6,
            },
            _ => -1,
        };

    // RULES-ASSUMPTION: the rules cover white dwarfs but not black holes, neutron stars or
    // pulsars. Those are placed by the white dwarf rules, as the other kind of stellar remnant.
    private static bool IsWhiteDwarf(SystemStar star) =>
        star.Kind is StarKind.WhiteDwarf or StarKind.Remnant;

    private static bool IsCompanionSlot(int slot) => slot % 2 == 1;

    private static int NextMainSlot(int slot) => IsCompanionSlot(slot) ? slot + 1 : slot;
}
