using System.Globalization;
using System.Text.RegularExpressions;

namespace MTU.Core;

/// <summary>What a stellar classification describes. Remnants are black holes, neutron stars and
/// pulsars.</summary>
public enum StarKind
{
    Star,
    BrownDwarf,
    WhiteDwarf,
    Remnant,
}

public sealed record SystemStar(string Designation, string Code, string Description)
{
    public StarKind Kind { get; init; }

    /// <summary>The spectral type letter (O, B, A, F, G, K, M...), or the letter after the D of a
    /// white dwarf when it has one. Null for a brown dwarf, a remnant or a plain "D".</summary>
    public char? SpectralType { get; init; }

    /// <summary>The spectral decimal, 0 to 9.</summary>
    public int? SpectralDecimal { get; init; }

    /// <summary>The size (luminosity class) as it is usually written: Ia, Ib, I, II, III, IV, V or
    /// VI. Null for brown dwarfs, white dwarfs and remnants.</summary>
    public string? Size { get; init; }
}

public sealed record SystemData(
    IReadOnlyList<SystemStar> Stars,
    bool StellarDataKnown,
    int? Worlds,
    int? GasGiants,
    int? AsteroidBelts,
    int? OtherWorlds,
    bool MainWorldIsBelt,
    bool MainWorldIsSatellite
)
{
    /// <summary>The belts in the system: <see cref="AsteroidBelts"/> (PBG B), and one more when
    /// the main world is itself a belt, because B leaves the main world out.</summary>
    public int? TotalAsteroidBelts => MainWorldIsBelt ? AsteroidBelts + 1 : AsteroidBelts;

    /// <summary>What a satellite main world orbits: one of the gas giants when the system has
    /// any, and otherwise one of the other worlds. Unknown when the number of gas giants is.</summary>
    public SatelliteHost MainWorldHost =>
        !MainWorldIsSatellite ? SatelliteHost.None
        : GasGiants is null ? SatelliteHost.Unknown
        : GasGiants > 0 ? SatelliteHost.GasGiant
        : SatelliteHost.OtherWorld;

    /// <summary>Shown below the counts only when they can't say it: a satellite main world in a
    /// system whose number of gas giants is unknown.</summary>
    public string? MainWorldNote =>
        MainWorldHost == SatelliteHost.Unknown ? "The main world is a satellite." : null;

    /// <summary>True for a close satellite main world (Lk), tidally locked to the world it
    /// orbits. A satellite main world that isn't close is a far one (Sa).</summary>
    public bool MainWorldIsCloseSatellite { get; init; }

    /// <summary>
    /// How many orbits the main world's climate trade codes put it from the habitable zone: -1
    /// for Hot or Tropic (Ho, Tr), +1 for Cold or Tundra (Co, Tu), +2 for Frozen (Fr), else 0.
    /// </summary>
    public int MainWorldOrbitOffset { get; init; }

    /// <summary>True for a Twilight Zone main world (Tz), which is in orbit 0 or 1.</summary>
    public bool MainWorldInTwilightZone { get; init; }

    /// <summary>The main world's Size from its UWP, or null when the UWP doesn't give it.</summary>
    public int? MainWorldSize { get; init; }

    /// <summary>The main world's UWP as the data has it.</summary>
    public string MainWorldUwp { get; init; } = "";
}

/// <summary>Which of a system's worlds a satellite main world orbits.</summary>
public enum SatelliteHost
{
    None,
    GasGiant,
    OtherWorld,
    Unknown,
}

/// <summary>System data and terminology displayed alongside the UWP.</summary>
/// <remarks>
/// Stellar and PBG codes: https://travellermap.com/doc/secondsurvey.
/// World counts follow T5 Book 3: W is the total number of worlds in the system, including the
/// main world, belts (PBG B) and gas giants (PBG G), but not worldlets or satellites other than
/// a satellite main world. A main-world asteroid belt counts towards W but not towards B.
/// </remarks>
public static partial class SystemDataLookup
{
    private const string Digits = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private static readonly IReadOnlyDictionary<char, string> SpectralTypes = new Dictionary<
        char,
        string
    >
    {
        ['O'] = "Blue",
        ['B'] = "Blue-white",
        ['A'] = "White",
        ['F'] = "Yellow-white",
        ['G'] = "Yellow",
        ['K'] = "Orange",
        ['M'] = "Red",
        ['L'] = "L-type",
        ['T'] = "T-type",
        ['Y'] = "Y-type",
    };
    private static readonly IReadOnlyDictionary<string, string> LuminosityTypes = new Dictionary<
        string,
        string
    >
    {
        ["IA"] = "Bright Supergiant",
        ["IAB"] = "Intermediate Supergiant",
        ["IB"] = "Supergiant",
        ["I"] = "Supergiant",
        ["II"] = "Bright Giant",
        ["III"] = "Giant",
        ["IV"] = "Subgiant",
        ["V"] = "Main Sequence",
        ["VI"] = "Subdwarf",
        ["VII"] = "White Dwarf",
        ["D"] = "White Dwarf",
    };
    private static readonly IReadOnlyDictionary<string, string> SpecialTypes = new Dictionary<
        string,
        string
    >
    {
        ["BD"] = "Brown Dwarf",
        ["BH"] = "Black Hole",
        ["NS"] = "Neutron Star",
        ["PSR"] = "Pulsar",
    };

    // Consume complete classifications, not individual whitespace-separated words:
    // e.g. "F7 V BD M3 V" contains three stellar objects, not five.
    [GeneratedRegex(
        @"\G\s*(?:(?<special>PSR|BD|BH|NS|D[ABFOQZCGKMX]?)|(?<spectral>[OBAFGKMLTY])(?<subtype>[0-9]?)\s*(?<luminosity>IAB|IA|IB|III|II|IV|VII|VI|V|I|D))(?=\s|$)",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex StarPattern();

    public static SystemData Describe(SelectedWorld world)
    {
        var uwp = world.Uwp.Trim().ToUpperInvariant();
        var remarks = world.Remarks.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var belt =
            (uwp.Length == 9 && uwp[7] == '-' && uwp[1] == '0')
            || remarks.Contains("As", StringComparer.OrdinalIgnoreCase);
        // Sa is a satellite and Lk a close satellite, tidally locked to its world.
        bool Has(string code) => remarks.Contains(code, StringComparer.OrdinalIgnoreCase);
        var moon = Has("Sa") || Has("Lk");

        int? worlds = int.TryParse(
            world.W.Trim(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var count
        )
            ? count
            : null;
        var asteroidBelts = PbgDigit(world.Pbg, 1);
        var gasGiants = PbgDigit(world.Pbg, 2);
        var (stars, stellarDataKnown) = ParseStars(world.Stellar);
        return new SystemData(
            stars,
            stellarDataKnown,
            worlds,
            gasGiants,
            asteroidBelts,
            OtherWorlds(worlds, gasGiants, asteroidBelts),
            belt,
            moon && !belt
        )
        {
            MainWorldIsCloseSatellite = moon && !belt && Has("Lk"),
            // Frozen is the furthest out, so it wins over Cold; a world is not both hot and cold.
            MainWorldOrbitOffset =
                Has("Fr") ? 2
                : Has("Co") || Has("Tu") ? 1
                : Has("Ho") || Has("Tr") ? -1
                : 0,
            MainWorldInTwilightZone = Has("Tz"),
            MainWorldUwp = world.Uwp.Trim(),
            MainWorldSize =
                uwp.Length >= 2 && Digits.IndexOf(uwp[1]) is >= 0 and var size ? size : null,
        };
    }

    // The same whether the main world is a belt, a satellite or neither: it counts once towards
    // W and never towards B or G. Data with W too small for its belts, gas giants and main world
    // leaves the count unknown rather than negative.
    private static int? OtherWorlds(int? worlds, int? gasGiants, int? belts) =>
        worlds is { } total
        && gasGiants is { } giants
        && belts is { } beltCount
        && total - giants - beltCount - 1 >= 0
            ? total - giants - beltCount - 1
            : null;

    private static string StarDesignation(int index)
    {
        var designation = "";
        do
        {
            designation = (char)('A' + index % 26) + designation;
            index = index / 26 - 1;
        } while (index >= 0);
        return designation;
    }

    // "IA" -> "Ia", "IAB" -> "Iab"; the other sizes are written in capitals.
    private static string SizeCode(string luminosity) =>
        luminosity.Length > 1 && luminosity[1] is 'A' or 'B'
            ? "I" + luminosity[1..].ToLowerInvariant()
            : luminosity;

    private static int? PbgDigit(string pbg, int position)
    {
        var text = pbg.Trim().ToUpperInvariant();
        if (text.Length != 3)
            return null;
        var value = Digits.IndexOf(text[position]);
        return value >= 0 ? value : null;
    }

    /// <summary>The stars in a Stellar value, in source order. Known is false, with no stars, when
    /// the value is empty or any part of it isn't a recognised classification.</summary>
    public static (IReadOnlyList<SystemStar> Stars, bool Known) ParseStars(string stellar)
    {
        var text = stellar.Trim().ToUpperInvariant();
        if (text.Length == 0)
            return ([], false);
        var stars = new List<SystemStar>();
        var position = 0;
        while (position < text.Length)
        {
            var match = StarPattern().Match(text, position);
            // Do not report a misleading count if any part of the stored data is unrecognised.
            if (!match.Success)
                return ([], false);
            if (match.Groups["spectral"].Success)
            {
                var spectral = match.Groups["spectral"].Value[0];
                var subtype = match.Groups["subtype"].Value;
                var luminosity = match.Groups["luminosity"].Value;
                var whiteDwarf = luminosity is "VII" or "D";
                stars.Add(
                    new SystemStar(
                        StarDesignation(stars.Count),
                        $"{spectral}{subtype} {SizeCode(luminosity)}",
                        $"{SpectralTypes[spectral]} {LuminosityTypes[luminosity]}"
                    )
                    {
                        Kind = whiteDwarf ? StarKind.WhiteDwarf : StarKind.Star,
                        SpectralType = spectral,
                        SpectralDecimal = subtype.Length == 1 ? subtype[0] - '0' : null,
                        Size = whiteDwarf ? null : SizeCode(luminosity),
                    }
                );
            }
            else
            {
                var code = match.Groups["special"].Value;
                stars.Add(
                    new SystemStar(
                        StarDesignation(stars.Count),
                        code,
                        code.StartsWith('D') ? "White Dwarf" : SpecialTypes[code]
                    )
                    {
                        Kind =
                            code.StartsWith('D') ? StarKind.WhiteDwarf
                            : code == "BD" ? StarKind.BrownDwarf
                            : StarKind.Remnant,
                        SpectralType = code.StartsWith('D') && code.Length == 2 ? code[1] : null,
                    }
                );
            }
            position = match.Index + match.Length;
        }
        return (stars, true);
    }
}
