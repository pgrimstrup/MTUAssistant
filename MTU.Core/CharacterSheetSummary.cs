using System.Globalization;

namespace MTU.Core;

/// <summary>The one-line summaries at the top of the character sheet's Augments, Armour and
/// Weapons tabs. They only describe what is recorded: the Combat Tracker works out what applies
/// to an attack.</summary>
public static class CharacterSheetSummary
{
    private static string Signed(int value) =>
        value.ToString("+0;-0;+0", CultureInfo.InvariantCulture);

    /// <summary>The total of the Augments for each thing they change, as in
    /// "INT +1 / Gun Combat +1 / Initiative +1": attributes in profile order, then skills by
    /// name, Initiative, attack rolls and Protection. A total of zero is left out, and exceptions
    /// are not taken into account. Empty with nothing to show.</summary>
    public static string Augments(IEnumerable<Augment>? augments)
    {
        var all = (augments ?? []).ToArray();
        int Total(AugmentType type) => all.Where(a => a.Type == type).Sum(a => a.Dm);
        var parts = new List<(string Label, int Total)>();
        foreach (var target in AugmentRules.AttributeTargets)
            parts.Add(
                (
                    target,
                    all.Where(a =>
                            a.Type == AugmentType.Attribute
                            && a.Target.Equals(target, StringComparison.OrdinalIgnoreCase)
                        )
                        .Sum(a => a.Dm)
                )
            );
        parts.AddRange(
            all.Where(a => a.Type == AugmentType.Skill)
                .GroupBy(a => a.Target, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => (group.First().Target, group.Sum(a => a.Dm)))
        );
        parts.Add(("Initiative", Total(AugmentType.Initiative)));
        parts.Add(("Attacks", Total(AugmentType.Combat)));
        parts.Add(("DR", Total(AugmentType.Protection)));
        return string.Join(
            " / ",
            parts
                .Where(part => part.Total != 0)
                .Select(part => $"{part.Label} {Signed(part.Total)}")
        );
    }

    private static EquipmentItem[] Worn(
        IEnumerable<CharacterEquipmentDetails>? equipment,
        EquipmentKind kind
    ) =>
        (equipment ?? [])
            .Where(e => e.Equipped && e.Equipment.Kind == kind)
            .Select(e => e.Equipment)
            .ToArray();

    /// <summary>The base Protection of all the armour worn, added together.</summary>
    public static int ArmourProtection(IEnumerable<CharacterEquipmentDetails>? equipment) =>
        Worn(equipment, EquipmentKind.Armour).Sum(armour => armour.Protection);

    /// <summary>The worn armour's Protection, as in "DR +17 / +10 vs Lasers / +8 vs Energy": the
    /// base total, then the total of each damage-specific value that any worn armour has. Empty
    /// with no armour worn.</summary>
    public static string Armour(IEnumerable<CharacterEquipmentDetails>? equipment)
    {
        var worn = Worn(equipment, EquipmentKind.Armour);
        if (worn.Length == 0)
            return "";
        var parts = new List<string> { $"DR {Signed(worn.Sum(armour => armour.Protection))}" };
        foreach (
            var (value, type) in new (Func<EquipmentItem, int?> Value, string Type)[]
            {
                (armour => armour.ProtectionL, "Lasers"),
                (armour => armour.ProtectionE, "Energy"),
                (armour => armour.ProtectionP, "Psionics"),
                (armour => armour.ProtectionK, "Kinetic"),
                (armour => armour.ProtectionD, "Disintegrators"),
            }
        )
        {
            var values = worn.Select(value).Where(v => v.HasValue).Select(v => v!.Value).ToArray();
            if (values.Length > 0)
                parts.Add($"{Signed(values.Sum())} vs {type}");
        }
        return string.Join(" / ", parts);
    }

    /// <summary>The equipped ranged weapon and the equipped melee weapon the Combat Tracker
    /// would attack with (the strongest of each, as CombatLoadout picks them), as in
    /// "Gauss Pistol / 30m 3D / Stunstick / Melee 2D". Empty with no weapon equipped: fighting
    /// unarmed is not listed.</summary>
    public static string Weapons(IEnumerable<CharacterEquipmentDetails>? equipment)
    {
        var loadout = new CombatLoadout((equipment ?? []).ToArray());
        var parts = new List<string>();
        foreach (
            var weapon in new[]
            {
                loadout.RangedWeapon?.Equipment,
                loadout.EquippedMeleeWeapon?.Equipment,
            }
        )
        {
            if (weapon is null)
                continue;
            var range =
                weapon.Range > 0
                    ? $"{weapon.Range.ToString("0.##", CultureInfo.InvariantCulture)}m"
                    : "Melee";
            parts.Add(weapon.Name);
            parts.Add($"{range} {weapon.Damage}".Trim());
        }
        return string.Join(" / ", parts);
    }
}
