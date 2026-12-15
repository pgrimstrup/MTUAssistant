namespace MTU.Core;

/// <summary>What a world or satellite is tidally locked to, if anything.</summary>
public enum TidalLock
{
    None,

    /// <summary>A world in orbit 0 or 1 of its star (T5's Twilight Zone): one side always faces
    /// the star, so it has no day.</summary>
    Star,

    /// <summary>A satellite that always shows its world the same face: a close satellite (T5),
    /// or a far one whose rolled day would be longer than its orbit.</summary>
    World,

    /// <summary>A world locked to its close binary satellite: the two always face each other,
    /// and the world's day is the length of their orbit.</summary>
    Satellite,
}

/// <summary>
/// The day length of every world and satellite: its rotation period, or a tidal lock. The lock
/// rules are T5's; the rolls for the worlds that aren't locked are the GM's house rule.
/// ARCHITECTURE.md (Day length and tidal locking) has the detail.
/// </summary>
public static class WorldRotation
{
    /// <summary>The orbits of a star in which a world is locked to it.</summary>
    public const int LastLockedOrbit = 1;

    /// <summary>
    /// Adds the day lengths to a system whose masses and periods are worked out. Every world
    /// and satellite but a belt rolls 2D, in list order, whether or not it turns out to be
    /// locked, so one world's lock never moves another's roll.
    /// </summary>
    public static StarOrbitData AddDays(StarOrbitData system, Func<int> d6)
    {
        if (!system.Known)
            return system;
        return system with
        {
            Groups =
            [
                .. system.Groups.Select(group => group with { Worlds = Days(group.Worlds, d6) }),
            ],
        };
    }

    private static List<PlacedWorld> Days(IReadOnlyList<PlacedWorld> worlds, Func<int> d6)
    {
        var result = new List<PlacedWorld>(worlds.Count);
        for (var index = 0; index < worlds.Count; index++)
        {
            var placed = worlds[index];
            if (placed.Type == WorldType.AsteroidBelt)
            {
                result.Add(placed);
                continue;
            }
            var hours = RolledHours(placed.Size, d6() + d6());
            // RULES-ASSUMPTION: a day is the time to turn once against the stars, so a locked
            // body's day is its orbit. A locked satellite with no period has no day.
            var orbitHours = placed.PeriodDays * 24;
            (TidalLock Lock, double? Hours) day = placed switch
            {
                { IsSatellite: false, Orbit: <= LastLockedOrbit } => (TidalLock.Star, 0),
                { IsSatellite: false }
                    when index + 1 < worlds.Count
                        && worlds[index + 1]
                            is {
                                IsSatellite: true,
                                IsDoublePlanet: true,
                                Band: SatelliteBand.Close,
                                PeriodDays: { } pairDays,
                            } => (TidalLock.Satellite, pairDays * 24),
                { IsSatellite: false } => (TidalLock.None, hours),
                { Band: SatelliteBand.Close } => (TidalLock.World, orbitHours),
                _ when orbitHours < hours => (TidalLock.World, orbitHours),
                _ => (TidalLock.None, hours),
            };
            result.Add(placed with { Lock = day.Lock, DayHours = day.Hours });
        }
        return result;
    }

    /// <summary>A day length as it is shown: "0" for a world locked to its star, otherwise as
    /// a period ("24.0 hours", "6.4 days").</summary>
    public static string DayText(double hours) =>
        hours == 0 ? "0" : OrbitalPeriods.PeriodText(hours / 24);

    /// <summary>
    /// HOUSE RULE (the GM's): the day of a world or satellite that isn't locked, in hours, from
    /// a 2D roll. A gas giant's is 2D + 6 (8 to 18), a world of Size 0 to 2's 2D + 4 (6 to 16)
    /// and a larger world's 2D × 3 + 6 (12 to 42). The real planets fit: Jupiter 10, Saturn 11,
    /// Uranus and Neptune 16 to 17, Ceres 9, the Earth 24 and Mars 25 hours.
    /// </summary>
    public static double RolledHours(int? size, int roll2D) =>
        size switch
        {
            >= 20 => roll2D + 6,
            <= 2 => roll2D + 4,
            // RULES-ASSUMPTION: a main world whose UWP gives no Size rolls as a larger world.
            _ => roll2D * 3 + 6,
        };
}
