using System.Text.RegularExpressions;

namespace MTU.Core;

/// <summary>Reads the weapon traits that change an attack roll or its result from a weapon's
/// free-text Traits, such as "AP 4, Bulky, Smasher".</summary>
public static class WeaponTraits
{
    private static bool Has(string? traits, string pattern) =>
        Regex.IsMatch(traits ?? "", pattern, RegexOptions.IgnoreCase);

    public static bool VeryBulky(string? traits) => Has(traits, @"\bVery\s+Bulky\b");

    /// <summary>Bulky on its own: "Very Bulky" does not count.</summary>
    public static bool Bulky(string? traits) => Has(traits, @"(?<!\bVery\s+)\bBulky\b");

    public static bool Smart(string? traits) => Has(traits, @"\bSmart\b");

    public static bool Smasher(string? traits) => Has(traits, @"\bSmasher\b");

    public static bool VeryDangerous(string? traits) => Has(traits, @"\bVery\s+Dangerous\b");

    /// <summary>Dangerous on its own: "Very Dangerous" does not count.</summary>
    public static bool Dangerous(string? traits) => Has(traits, @"(?<!\bVery\s+)\bDangerous\b");

    /// <summary>The attack DM for firing a Bulky or Very Bulky weapon with the given STR DM: the
    /// shortfall against +1 (Bulky, so STR 9 or more has none) or +2 (Very Bulky, STR 12 or
    /// more). Zero for any other weapon. Very Bulky wins when a weapon lists both.</summary>
    public static int BulkyDm(string? traits, int strengthDm) =>
        VeryBulky(traits) ? Math.Min(0, strengthDm - 2)
        : Bulky(traits) ? Math.Min(0, strengthDm - 1)
        : 0;

    /// <summary>The attack DM of a Smart weapon: its TL less the target's, kept from +1 to +6.</summary>
    public static int SmartDm(int weaponTl, int targetTl) => Math.Clamp(weaponTl - targetTl, 1, 6);

    /// <summary>The Effect at or below which the weapon explodes: -3 for Very Dangerous, -5 for
    /// Dangerous, and null for any other weapon.</summary>
    public static int? ExplodesAtEffect(string? traits) =>
        VeryDangerous(traits) ? -3
        : Dangerous(traits) ? -5
        : null;
}

/// <summary>The quality options of a character's weapon that change its damage.</summary>
public static class WeaponQuality
{
    /// <summary>An improvised weapon's damage: 1 less on each die, so "3D" becomes "3D-3" and
    /// "2D+2" becomes "2D". A flat number, or text that isn't a dice expression, is left alone.</summary>
    public static string ImprovisedDamage(string? damage)
    {
        var match = Regex.Match(
            Regex.Replace(damage ?? "", @"\s+", "").Replace('−', '-'),
            @"^(?<dice>\d*)D(?<sides>\d+|D)?(?<bonus>[+-]\d+)?(?<rest>(?:X|×|\*)\d+)?$",
            RegexOptions.IgnoreCase
        );
        if (!match.Success)
            return damage ?? "";
        var dice = match.Groups["dice"].Length == 0 ? 1 : int.Parse(match.Groups["dice"].Value);
        var bonus =
            (match.Groups["bonus"].Length == 0 ? 0 : int.Parse(match.Groups["bonus"].Value)) - dice;
        return $"{match.Groups["dice"].Value}D{match.Groups["sides"].Value}"
            + (bonus == 0 ? "" : bonus.ToString("+0;-0"))
            + match.Groups["rest"].Value;
    }

    /// <summary>A Deadly weapon's damage die: a 1 or 2 counts as 3 (or the die's top face, on a
    /// die smaller than that).</summary>
    public static Func<int, int> DeadlyDie(Func<int, int> die) =>
        sides => Math.Max(Math.Min(3, sides), die(sides));
}
