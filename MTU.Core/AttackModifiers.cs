using System.Text.Json.Serialization;

namespace MTU.Core;

public sealed record AttackModifier(string Name, int Dm);

public sealed record AttackModifierSummary(
    IReadOnlyList<AttackModifier> Rows,
    string? UnavailableReason = null
)
{
    [JsonIgnore]
    public int Total => Rows.Sum(row => row.Dm);

    [JsonIgnore]
    public bool CanResolve => UnavailableReason is null;
}

public static class AttackModifierCalculator
{
    public static AttackModifierSummary? Calculate(
        Encounter encounter,
        SceneCombatant actor,
        IReadOnlyList<SceneCombatant> entries,
        CombatLoadout? loadout,
        int targetIndex = 0,
        // Finds a target's loadout, for the modifiers that depend on what it wears (Smart).
        Func<SceneCombatant, CombatLoadout?>? loadoutFor = null
    )
    {
        var rootState = encounter.ActionFor(actor.Id);
        if (
            rootState.ActionsResolved
            && rootState.AutoAttackResults?.FirstOrDefault(r => r.TargetIndex == targetIndex)
                is { } saved
        )
            return saved.Modifiers;
        var state = encounter.AttackStateFor(actor.Id, targetIndex);
        var melee = state.MajorAction == "Melee Attack";
        if (!melee && state.MajorAction != "Ranged Attack" && !state.IsSelected("Aim"))
            return null;
        if (state.ActionsResolved && state.ResolvedAttackModifiers is { } resolved)
            return resolved;
        if (melee && actor.IsAnimal && (actor.NaturalAttacks?.Count ?? 0) == 0)
            return new([], "No natural attacks recorded.");
        actor = CombatLoadout.AttackPosition(state, actor);
        var weapon = loadout?.WeaponFor(state) ?? (melee ? CombatLoadout.UnarmedWeapon : null);
        if (weapon is null)
            return new(
                [],
                $"Equip a {(melee ? "melee" : "ranged")} weapon to calculate attack modifiers."
            );
        var rows = new List<AttackModifier>();
        var required = weapon.Equipment.RequiredSkill;
        rows.Add(
            new(
                required ?? "Weapon skill",
                string.IsNullOrWhiteSpace(required) ? 0
                    : actor.IsAnimal && melee ? SkillRules.Rank(actor.Skills ?? [], required) ?? 0
                    : SkillRules.Dm(actor.Skills ?? [], required)
            )
        );
        var aim =
            melee || state.AutomaticFire ? 0
            : state.MajorAction == "Ranged Attack" ? state.RangedAimBonus
            : state.AimBonus;
        // RULES-ASSUMPTION: an Augment with the Aiming exception gives nothing on a Ranged Attack
        // that has an Aim bonus, whatever its type; it still counts for a melee attack and for
        // automatic fire, which gets no Aim bonus. A Skill Augment is a DM on the attack roll, shown
        // as its own row, and never changes the skill level (so not Dodge or Parry either).
        var aiming = !melee && aim > 0;
        var augments = actor.Augments ?? [];
        static string AugmentRow(Augment augment, bool effective) =>
            $"Augment: {augment.Name}" + (effective ? "" : " (not while aiming)");
        foreach (var augment in augments.Where(a => AugmentRules.AppliesToSkill(a, required)))
        {
            var effective = AugmentRules.Effective(augment, aiming);
            rows.Add(new(AugmentRow(augment, effective), effective ? augment.Dm : 0));
        }
        var health = encounter.Health(actor);
        // An Attribute Augment is already in the scores. One switched off by aiming is taken back
        // out of the STR and DEX used for this attack.
        var excepted = aiming
            ? AugmentRules.AttributeBonus(augments, onlyExcepted: true)
            : new int[2];
        var dexterityDm = Encounter.Dm(Math.Max(0, health.Dexterity - excepted[1]));
        var strengthDm = Encounter.Dm(Math.Max(0, health.Strength - excepted[0]));
        var usesMeleeSkill =
            required is not null
            && (
                required.Trim().Equals("Melee", StringComparison.OrdinalIgnoreCase)
                || required.TrimStart().StartsWith("Melee (", StringComparison.OrdinalIgnoreCase)
            );
        if (!actor.IsAnimal)
            rows.Add(
                usesMeleeSkill && strengthDm > dexterityDm
                    ? new("STR", strengthDm)
                    : new("DEX", dexterityDm)
            );
        if (aiming)
            foreach (
                var augment in augments.Where(a =>
                    a.Type == AugmentType.Attribute
                    && a.Target is ("STR" or "DEX")
                    && !AugmentRules.Effective(a, aiming)
                )
            )
                rows.Add(new(AugmentRow(augment, false), 0));
        foreach (var augment in augments.Where(a => a.Type == AugmentType.Combat))
        {
            var effective = AugmentRules.Effective(augment, aiming);
            rows.Add(new(AugmentRow(augment, effective), effective ? augment.Dm : 0));
        }
        if (aim > 0)
        {
            var carriesAim =
                state.MajorAction == "Ranged Attack"
                    ? state.ColumnActions(1).All(action => action == "Aim")
                    : state.MajorAction is null
                        && state
                            .ColumnActions(1)
                            .Concat(state.ColumnActions(3))
                            .All(action => action == "Aim");
            var carried = carriesAim ? Math.Min(Math.Max(0, state.CarriedAimBonus), aim) : 0;
            rows.Add(new(carried > 0 ? $"Aim (+{carried} carried over)" : "Aim", aim));
        }
        if (state.ReactionCount > 0)
            rows.Add(new("Reactions Made", -state.ReactionCount));
        // Bulky and Very Bulky use the current STR, like the STR row, so a wounded arm counts.
        // A Bipod or Gyro-stabiliser Rig removes both; a Gyrostabiliser removes Bulky only.
        var veryBulky = WeaponTraits.VeryBulky(weapon.Equipment.Traits);
        var steadied =
            weapon.SupportsAttachments
            && (weapon.Bipod || weapon.GyrostabiliserRig || (weapon.Gyrostabiliser && !veryBulky));
        if (
            !actor.IsAnimal
            && !steadied
            && WeaponTraits.BulkyDm(weapon.Equipment.Traits, strengthDm) is < 0 and var bulky
        )
            rows.Add(new(veryBulky ? "Very Bulky" : "Bulky", bulky));
        if (weapon.SupportsQuality && weapon.Accurate)
            rows.Add(new("Accurate", 1));
        if (weapon.SupportsQuality && weapon.Improvised)
            rows.Add(new("Improvised", -1));
        var target = entries.FirstOrDefault(e => e.Id == state.TargetId);
        if (target is null)
            return new(rows, "Select a target to calculate attack modifiers.");
        if (
            state.SelectedElevated
            || (state.SelectedFlying && !encounter.ActionFor(target.Id).SelectedFlying)
        )
            rows.Add(new("Elevated", 1));
        if (target.IsAnimal)
        {
            var large = AnimalCombat.Trait(target.AnimalTraits, "Large");
            var small = AnimalCombat.Trait(target.AnimalTraits, "Small");
            if (large > 0)
                rows.Add(new("Target Large", large));
            if (small > 0)
                rows.Add(new("Target Small", -small));
        }
        if (WeaponTraits.Smart(weapon.Equipment.Traits))
            rows.Add(new("Smart", SmartDm(weapon.Equipment, target, loadoutFor?.Invoke(target))));
        if (!melee && (!actor.OnMap || !target.OnMap))
            return new(rows, "Place both tokens to calculate range and sight modifiers.");
        var distance = melee
            ? 0
            : Math.Sqrt(
                Math.Pow(target.Column!.Value - actor.Column!.Value, 2)
                    + Math.Pow(target.Row!.Value - actor.Row!.Value, 2)
            ) * 1.5;
        var rangedState =
            state.MajorAction == "Ranged Attack"
                ? state
                : new CombatantActionState(MajorAction: "Ranged Attack", CarriedAimBonus: aim);
        var band = melee ? null : loadout!.TargetBand(rangedState, actor, target);
        var rangeDm = band switch
        {
            "Short Range" => 1,
            "Long Range" => -2,
            "Extreme Range" => -4,
            _ => 0,
        };
        if (rangeDm != 0 || rootState.FullAuto)
            rows.Add(new(rootState.FullAuto ? "Range" : band!, rangeDm));
        var targetState = encounter.ActionFor(target.Id);
        var targetProne =
            targetState.SelectedStance == "Prone"
            || state.TargetReaction == "Dive for Prone"
            || (
                state.TargetReaction == "Dive for Cover"
                && (state.TargetReactionStance ?? targetState.SelectedStance) == "Prone"
            );
        var hiding = targetState.Hiding || state.TargetReaction == "Dive for Cover";
        var cover = hiding || targetState.BehindCover || state.TargetReaction == "Dive for Cover";
        if (targetProne)
            rows.Add(new("Target prone", -1));
        // The X-Ray Outlining Aid only takes away the cover DM: it is a 0 row, never a bonus.
        var seesThroughCover = !melee && weapon.XRayOutliningAid;
        if (cover)
            rows.Add(
                new(
                    (hiding ? "Target Hiding" : "Target behind cover")
                        + (seesThroughCover ? " (X-Ray Outlining Aid)" : ""),
                    seesThroughCover ? 0 : -2
                )
            );
        if (state.TargetReaction == "Dodge")
        {
            var dex = Encounter.Dm(encounter.Health(target).Dexterity);
            var athletics = SkillRules.Rank(target.Skills ?? [], "Athletics (Dexterity)") ?? 0;
            rows.Add(new("Target Dodge", -Math.Max(1, Math.Max(dex, athletics))));
        }
        // All eight neighbouring squares count as adjacent, including diagonals.
        var closeCombat = AnimalCombat.InMeleeReach(actor, target);
        var smasher = WeaponTraits.Smasher(weapon.Equipment.Traits);
        if (melee && closeCombat && state.TargetReaction == "Parry" && smasher)
            rows.Add(new("Smasher — cannot be parried", 0));
        if (melee && closeCombat && state.TargetReaction == "Parry" && !smasher)
        {
            var bestMelee = CharacterSkillCatalogue
                .Find("Melee")!
                .Specialities.Select(speciality =>
                    SkillRules.Rank(target.Skills ?? [], $"Melee ({speciality})") ?? 0
                )
                .Max();
            rows.Add(new("Target Parry", -Math.Max(1, bestMelee)));
        }
        if (!melee && weapon.LaserSight && distance < 50)
            rows.Add(new("Laser Sights", 1));
        if (!melee && weapon.HolographicSight && distance >= 50)
            rows.Add(new("Holographic Sights", 1));
        if (!melee && weapon.SmartTracker && state.TargetTagged)
            rows.Add(new("Smart Tracker — tagged target", 2));
        if (!melee && weapon.Phud)
            rows.Add(new("P-HUD", 1));
        return new(
            rows,
            melee && (!actor.OnMap || !target.OnMap)
                    ? "Place both tokens to determine close combat range."
                : melee && !closeCombat ? "Out of Range: target is not in Close Combat."
                : band == "Out of Range" ? "Ranged attack cannot be made: target is out of range."
                : state.SelectedHiding ? "Stop Hiding before making an attack."
                : null
        );
    }

    // RULES-ASSUMPTION: a Smart weapon compares its TL with the TL of the target's armour (Paul's
    // ruling, 6 Dec 2026): of several layers, the one with the highest base Protection, and the
    // first of those in a tie. A target with no armour, and an animal (whose Natural Armour has
    // no TL), gives the rule's minimum of DM+1. The row is cast to players for a Traveller's attack
    // like any other, though it hints at the target's armour TL (also Paul's choice, 6 Dec 2026).
    private static int SmartDm(
        EquipmentItem weapon,
        SceneCombatant target,
        CombatLoadout? targetLoadout
    ) =>
        !target.IsAnimal && targetLoadout?.HeaviestArmour is { } armour
            ? WeaponTraits.SmartDm(weapon.Tl, armour.Tl)
            : 1;
}
