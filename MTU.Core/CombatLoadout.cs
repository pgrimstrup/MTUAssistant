using System.Text.RegularExpressions;

namespace MTU.Core;

/// <summary>A ranged weapon's bands. ExtremeRange is where Extreme Range ends when that isn't
/// four times Range: a Shoulder Stock stretches Range but not the far limit. 0 means four times.</summary>
public sealed record CombatWeaponRange(
    double Range,
    bool Scope,
    int AimBonus,
    double ExtremeRange = 0
)
{
    public string? Band(double distance)
    {
        if (Range <= 0)
            return null;
        if (distance > 100 && !(Scope && AimBonus >= 1))
            return "Extreme Range";
        return distance < Range * .25 ? "Short Range"
            : distance < Range ? "Medium Range"
            : distance < Range * 2 ? "Long Range"
            : distance < (ExtremeRange > 0 ? ExtremeRange : Range * 4) ? "Extreme Range"
            : "Out of Range";
    }
}

public sealed record AttackOrigin(int Column, int Row);

public sealed record ProtectionContribution(int Value, string? Label = null)
{
    public string Description => $"DR +{Value}" + (Label is null ? "" : $" {Label}");
}

public sealed class CombatLoadout(
    IReadOnlyList<CharacterEquipmentDetails> equipment,
    bool naturalWeapons = false
)
{
    private IEnumerable<CharacterEquipmentDetails> Equipped => equipment.Where(e => e.Equipped);
    public int AutoScore => AutoFire.Score(RangedWeapon?.Equipment.Traits);
    public bool HasSmartTracker => Equipped.Any(e => e.SupportsAttachments && e.SmartTracker);
    public CharacterEquipmentDetails? RangedWeapon => StrongestWeapon(true);
    public IReadOnlyList<CharacterEquipmentDetails> NaturalWeapons =>
        naturalWeapons
            ? Equipped.Where(e => e.Equipment.Kind == EquipmentKind.Weapon).ToArray()
            : [];
    public CharacterEquipmentDetails MeleeWeapon => EquippedMeleeWeapon ?? UnarmedWeapon;

    /// <summary>The strongest equipped melee weapon, or null when the character would fight
    /// unarmed.</summary>
    public CharacterEquipmentDetails? EquippedMeleeWeapon => StrongestWeapon(false);
    public static CharacterEquipmentDetails UnarmedWeapon =>
        new()
        {
            Equipped = true,
            Equipment = new()
            {
                Kind = EquipmentKind.Weapon,
                Name = "Unarmed",
                RequiredSkill = "Melee (Unarmed)",
                Damage = "1D",
            },
        };

    private CharacterEquipmentDetails? StrongestWeapon(bool ranged) =>
        Equipped
            .Where(e =>
                e.Equipment.Kind == EquipmentKind.Weapon && (e.Equipment.Range > 0) == ranged
            )
            .OrderByDescending(e => AverageDamage(e.Equipment.Damage))
            .FirstOrDefault();

    // Compare expected damage; equal or unrecognised expressions retain catalog order.
    public static double AverageDamage(string damage)
    {
        var text = Regex.Replace(damage ?? "", @"\s+", "").ToUpperInvariant().Replace('−', '-');
        var match = Regex.Match(
            text,
            @"^(?<dice>\d*)D(?<sides>\d+|D)?(?<bonus>[+-]\d+)?(?:(?:X|×|\*)(?<multiplier>\d+))?$"
        );
        if (!match.Success)
            return
                double.TryParse(
                    text,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var flat
                ) && double.IsFinite(flat)
                ? flat
                : -1;
        double Number(string group, double fallback) =>
            double.TryParse(
                match.Groups[group].Value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var number
            )
                ? number
                : fallback;
        var destructive = match.Groups["sides"].Value == "D";
        var average =
            (Number("dice", 1) * (Number("sides", 6) + 1) / 2 + Number("bonus", 0))
            * Number("multiplier", 1)
            * (destructive ? 10 : 1);
        return double.IsFinite(average) ? average : -1;
    }

    public CharacterEquipmentDetails? WeaponFor(CombatantActionState state) =>
        state.MajorAction == "Melee Attack"
            ? (
                naturalWeapons
                    ? NaturalWeapons.FirstOrDefault(w => w.Equipment.Id == state.NaturalAttackId)
                        ?? NaturalWeapons.FirstOrDefault()
                    : MeleeWeapon
            )
        : state.MajorAction == "Ranged Attack" || state.IsSelected("Aim") ? RangedWeapon
        : null;

    public string WeaponsFor(CombatantActionState state) =>
        state.MajorAction is "Melee Attack" or "Ranged Attack" || state.IsSelected("Aim")
            ? WeaponFor(state) is { } weapon
                ? DescribeWeapon(weapon)
                : ""
            : Weapons;

    private static string DescribeWeapon(CharacterEquipmentDetails weapon) =>
        $"{weapon.Equipment.Name} ({(weapon.Equipment.Range > 0 ? $"{weapon.Equipment.Range:0.##}m" : "Melee")}, {weapon.Equipment.Damage})";

    public int ArmourProtection =>
        Equipped
            .Where(e => e.Equipment.Kind == EquipmentKind.Armour)
            .Sum(e => e.Equipment.Protection);

    /// <summary>The equipped armour with the highest base Protection, or null with none. Equal
    /// layers keep their catalogue order.</summary>
    public EquipmentItem? HeaviestArmour =>
        Equipped
            .Where(e => e.Equipment.Kind == EquipmentKind.Armour)
            .Select(e => e.Equipment)
            .OrderByDescending(armour => armour.Protection)
            .FirstOrDefault();

    public int ArmourProtectionFor(EquipmentItem weapon, bool melee) =>
        ArmourProtectionPartsFor(weapon, melee).Sum(part => part.Value);

    public IReadOnlyList<ProtectionContribution> ArmourProtectionPartsFor(
        EquipmentItem weapon,
        bool melee
    )
    {
        var laser = Regex.IsMatch(weapon.Name, @"\bLaser\b", RegexOptions.IgnoreCase);
        var energy = string.Equals(
            weapon.RequiredSkill?.Trim(),
            "Gun Combat (Energy)",
            StringComparison.OrdinalIgnoreCase
        );
        var disintegrator = IsDisintegrator(weapon);
        return Equipped
            .Where(e => e.Equipment.Kind == EquipmentKind.Armour)
            .SelectMany(e =>
            {
                var armour = e.Equipment;
                var typed = TypedProtection(armour);
                return typed is null
                    ? new[] { new ProtectionContribution(armour.Protection) }
                    : [new ProtectionContribution(armour.Protection), typed];
            })
            .ToArray();

        // RULES-ASSUMPTION: each armour item gives its standard Protection plus one damage-specific
        // value, chosen by the weapon (Paul's ruling, 4 Dec 2026): Laser for a weapon with "Laser"
        // in its name, else Disintegrator for one with "Disintegrator" in its name, else Energy for
        // Gun Combat (Energy), else Kinetic. Melee attacks follow the same order, so a "Laser Sword"
        // uses the Laser value. A value that isn't set adds nothing and doesn't fall back.
        ProtectionContribution? TypedProtection(EquipmentItem armour)
        {
            var (value, label) =
                laser ? (armour.ProtectionL, "vs Lasers")
                : disintegrator ? (armour.ProtectionD, "vs Disintegrators")
                : energy ? (armour.ProtectionE, "vs Energy")
                : (armour.ProtectionK, "vs Kinetic");
            return value is int protection ? new(protection, label) : null;
        }
    }

    /// <summary>A weapon with the word "Disintegrator" in its name, in any letter case.</summary>
    public static bool IsDisintegrator(EquipmentItem weapon) =>
        Regex.IsMatch(weapon.Name, @"\bDisintegrator\b", RegexOptions.IgnoreCase);

    public string Armour =>
        string.Join(
            ", ",
            Equipped
                .Where(e => e.Equipment.Kind == EquipmentKind.Armour)
                .Select(e => $"{e.Equipment.Name} (DR {e.Equipment.Protection:+0;-0;+0})")
        );
    public string Weapons =>
        string.Join(
            ", ",
            Equipped.Where(e => e.Equipment.Kind == EquipmentKind.Weapon).Select(DescribeWeapon)
        );

    public CombatWeaponRange? RangeFor(CombatantActionState state)
    {
        var weapon = RangedWeapon;
        // Long Range quality lengthens every band by half. A Shoulder Stock then stretches Short,
        // Medium and Long by a quarter and leaves the far end of Extreme where it was.
        // RULES-ASSUMPTION: a Shoulder Stock is offered on every ranged weapon; the GM decides
        // which weapons can take one.
        var range = (weapon?.Equipment.Range ?? 0) * (weapon?.LongRange == true ? 1.5 : 1);
        return weapon is null
            ? null
            : new(
                range * (weapon.ShoulderStock ? 1.25 : 1),
                !state.AutomaticFire
                    && (
                        weapon.Scope
                        // Holographic Sights grant the Scope trait.
                        || weapon.HolographicSight
                        || Regex.IsMatch(
                            weapon.Equipment.Traits,
                            @"\bScope\b",
                            RegexOptions.IgnoreCase
                        )
                    ),
                state.MajorAction == "Ranged Attack" ? state.RangedAimBonus : state.AimBonus,
                weapon.ShoulderStock ? range * 4 : 0
            );
    }

    // RULES-ASSUMPTION: the order of the columns decides where an attack is made from (Paul's
    // ruling, 5 Dec 2026). Move then attack: from the new position. Attack then Move: from the
    // square the combatant started the turn on, wherever the token has been dragged since.
    internal static SceneCombatant AttackPosition(
        CombatantActionState state,
        SceneCombatant actor
    ) =>
        AttackOriginFor(state, actor) is { } origin
            ? actor with
            {
                Column = origin.Column,
                Row = origin.Row,
            }
            : actor;

    /// <summary>The square an attack is made from when that isn't the token's own square: the
    /// turn's starting square, when the Move comes after the attack. Null otherwise. The map
    /// starts the target line here, so the line stays put while the token moves.</summary>
    public static AttackOrigin? AttackOriginFor(CombatantActionState state, SceneCombatant actor) =>
        !state.ActionsResolved
        && state.MajorAction is "Ranged Attack" or "Melee Attack"
        && state.ColumnActions(3).Contains("Move")
        && !state.ColumnActions(1).Contains("Move")
        && state.TurnOriginColumn is int column
        && state.TurnOriginRow is int row
        && (actor.Column != column || actor.Row != row)
            ? new(column, row)
            : null;

    public string? TargetBand(
        CombatantActionState state,
        SceneCombatant actor,
        SceneCombatant? target
    )
    {
        actor = AttackPosition(state, actor);
        return state.MajorAction == "Ranged Attack" && actor.OnMap && target is { OnMap: true }
            ? RangeFor(state)
                ?.Band(
                    Math.Sqrt(
                        Math.Pow(target.Column!.Value - actor.Column!.Value, 2)
                            + Math.Pow(target.Row!.Value - actor.Row!.Value, 2)
                    ) * 1.5
                )
            : null;
    }
}
