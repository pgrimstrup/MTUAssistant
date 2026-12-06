using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MTU.Core;

public sealed record CombatMishap(int Roll, int SkillDm, int IntelligenceDm)
{
    [JsonIgnore]
    public int Total => Roll + SkillDm + IntelligenceDm;

    [JsonIgnore]
    public string Description =>
        Total switch
        {
            <= 2 => "Self-hit for normal weapon damage.",
            <= 4 =>
                "Weapon dropped out of reach; unavailable for this fight and lost if forced to flee.",
            <= 6 => "Weapon dropped in sight; recover next round with a significant action.",
            7 =>
                "Minor weapon or grip problem; attack wasted. Restore use next round with a significant action and an Easy (6+) skill check; retry each round if unsuccessful.",
            <= 9 => "Severe weapon malfunction; workshop repairs required.",
            <= 11 => "Weapon destroyed by an ammunition explosion or serious structural damage.",
            _ => "Attack missed; no further mishap.",
        };

    [JsonIgnore]
    public string Summary =>
        $"Mishap check: rolled {Roll}, skill DM {SkillDm:+0;-0;0}, INT DM {IntelligenceDm:+0;-0;0} → {Total}. {Description}";
}

public sealed record AttackOutcome(
    int AttackRoll,
    int Modifier,
    int? DamageRoll,
    int OverallProtection,
    int ArmourPiercing,
    int? AppliedInjury = null,
    CombatMishap? Mishap = null,
    // Older saved encounters stored the one applicable tolerance's effects here; it is read
    // only when ToleranceEffect is missing.
    InjuryTolerance InjuryTolerance = InjuryTolerance.None,
    int WeaponDamageDice = 0,
    int? StrengthDamageDm = null,
    int BurstDamageBonus = 0,
    InjuryToleranceEffect? ToleranceEffect = null,
    // The Effect at or below which a Dangerous (-5) or Very Dangerous (-3) weapon explodes.
    int? ExplodesAtEffect = null
)
{
    /// <summary>The stacked Injury Tolerance effect applied to this attack's injury.</summary>
    [JsonIgnore]
    public InjuryToleranceEffect AppliedToleranceEffect =>
        ToleranceEffect ?? InjuryToleranceEffect.Of(InjuryTolerance);

    [JsonIgnore]
    public int Effect => AttackRoll + Modifier - 8;

    [JsonIgnore]
    public bool Hit => AttackRoll != 2 && Effect >= 0;

    [JsonIgnore]
    public bool IsMishap => AttackRoll == 2 && Modifier < 6;

    /// <summary>A Dangerous or Very Dangerous weapon missed badly enough to explode. The app only
    /// reports it; the GM applies the damage to the attacker and retires the weapon.</summary>
    [JsonIgnore]
    public bool WeaponExplodes => ExplodesAtEffect is int threshold && Effect <= threshold;

    [JsonIgnore]
    public int TotalDamage =>
        Hit && DamageRoll.HasValue
            ? Math.Max(0, DamageRoll.Value + Effect + (StrengthDamageDm ?? 0) + BurstDamageBonus)
            : 0;

    [JsonIgnore]
    public int RemainingProtection => Math.Max(0, OverallProtection - ArmourPiercing);

    [JsonIgnore]
    public int InjuryAfterProtection => Math.Max(0, TotalDamage - RemainingProtection);

    [JsonIgnore]
    public int CalculatedInjury =>
        InjuryToleranceRules.Apply(InjuryAfterProtection, AppliedToleranceEffect, WeaponDamageDice);

    [JsonIgnore]
    public string AttackSummary =>
        $"Rolled {AttackRoll} {(Modifier < 0 ? "-" : "+")} {Math.Abs(Modifier)} → {AttackRoll + Modifier} is a "
        + (
            IsMishap ? "Mishap"
            : !Hit ? "Miss"
            : $"Hit (Effect {Effect})"
        )
        + (WeaponExplodes ? " — Weapon Explodes" : "")
        + (Mishap is { } mishap ? $". {mishap.Summary}" : "");

    [JsonIgnore]
    public string? DamageSummary =>
        !Hit ? null
        : !DamageRoll.HasValue ? "Pending damage roll."
        : $"Rolled {DamageRoll}"
            + (
                StrengthDamageDm is int strength
                    ? $" {(strength < 0 ? "-" : "+")} STR DM {Math.Abs(strength)}"
                    : ""
            )
            + (BurstDamageBonus > 0 ? $" + Burst {BurstDamageBonus}" : "")
            + $" + Effect {Effect} → {TotalDamage} damage"
            + (AppliedInjury.HasValue ? $". {AppliedInjury} injury applied." : "");

    [JsonIgnore]
    public string Summary =>
        AttackSummary + (Hit && DamageRoll.HasValue ? ". " + DamageSummary : "");
}

public sealed class AttackResolution
{
    public int ActorId { get; }
    public int TargetId { get; }
    public string ActorName { get; }
    public string TargetName { get; }
    public EquipmentItem Weapon { get; }
    public AttackModifierSummary Modifiers { get; }
    public int OverallProtection { get; }
    public string ProtectionBreakdown { get; }
    public int ArmourPiercing { get; }
    public int TargetOriginalHp { get; }
    public int TargetRemainingHp { get; }
    public InjuryToleranceEffect ApplicableInjuryTolerance { get; }
    public int WeaponDamageDice { get; }
    public int? StrengthDamageDm { get; }
    public int TargetIndex { get; }
    public int BurstDamageBonus { get; }

    /// <summary>The weapon is of Deadly quality: damage dice showing 1 or 2 count as 3. The app
    /// applies it to the dice it rolls; the dialog reminds the GM when the dice are typed in.</summary>
    public bool Deadly { get; }
    public string? CalculatedInjuryColour
    {
        get
        {
            var outcome = Outcome;
            if (outcome is null || (outcome.Hit && !DamageRoll.HasValue))
                return null;
            if (!outcome.Hit || outcome.CalculatedInjury == 0)
                return "LimeGreen";
            if (outcome.CalculatedInjury > TargetRemainingHp)
                return "#ff8080";
            if (outcome.CalculatedInjury > TargetOriginalHp * .66m)
                return "Orange";
            if (outcome.CalculatedInjury > TargetOriginalHp * .33m)
                return "Yellow";
            return null;
        }
    }
    public int? AttackRoll { get; private set; }
    public int? DamageRoll { get; private set; }
    public int? Injury { get; private set; }
    public bool NpcMode { get; private set; }
    public string? RollError { get; private set; }
    public CombatMishap? Mishap { get; private set; }
    private readonly int mishapSkillDm;
    private readonly int mishapIntelligenceDm;
    public AttackOutcome? Outcome =>
        AttackRoll is int roll
            ? new(
                roll,
                Modifiers.Total,
                DamageRoll,
                OverallProtection,
                ArmourPiercing,
                Mishap: Mishap,
                WeaponDamageDice: WeaponDamageDice,
                StrengthDamageDm: StrengthDamageDm,
                BurstDamageBonus: BurstDamageBonus,
                ToleranceEffect: ApplicableInjuryTolerance,
                ExplodesAtEffect: WeaponTraits.ExplodesAtEffect(Weapon.Traits)
            )
            : null;
    public bool Ready =>
        Outcome is { } result && (!result.Hit || DamageRoll.HasValue) && Injury is >= 0;

    internal AttackResolution(
        SceneCombatant actor,
        SceneCombatant target,
        EquipmentItem weapon,
        AttackModifierSummary modifiers,
        int protection,
        int targetOriginalHp,
        int targetRemainingHp,
        IReadOnlyList<InjuryTolerance>? injuryTolerances,
        bool melee,
        int strengthDamageDm,
        string protectionBreakdown,
        int targetIndex,
        int burstDamageBonus,
        bool deadly = false
    )
    {
        Deadly = deadly;
        ActorId = actor.Id;
        TargetId = target.Id;
        TargetIndex = targetIndex;
        BurstDamageBonus = burstDamageBonus;
        TargetOriginalHp = targetOriginalHp;
        TargetRemainingHp = targetRemainingHp;
        ActorName = actor.Name;
        TargetName = target.Name;
        Weapon = weapon.Copy();
        StrengthDamageDm = melee ? strengthDamageDm : null;
        ApplicableInjuryTolerance = InjuryToleranceRules.Applicable(
            injuryTolerances,
            weapon,
            melee
        );
        WeaponDamageDice = InjuryToleranceRules.DamageDice(weapon.Damage);
        Modifiers = modifiers;
        mishapSkillDm = string.IsNullOrWhiteSpace(weapon.RequiredSkill)
            ? 0
            : SkillRules.Dm(actor.Skills ?? [], weapon.RequiredSkill)
                + AugmentRules.SkillDm(actor.Augments, weapon.RequiredSkill);
        mishapIntelligenceDm = Encounter.Dm(Encounter.Stat(actor, 3));
        OverallProtection = Math.Max(0, protection);
        ProtectionBreakdown = protectionBreakdown;
        var ap = Regex.Match(
            weapon.Traits,
            @"\bAP\s*(?:\(\s*|[:=]\s*)?(?<rating>\d+)\b",
            RegexOptions.IgnoreCase
        );
        ArmourPiercing = int.TryParse(ap.Groups["rating"].Value, out var rating) ? rating : 0;
        SetMode(actor.IsNpc);
    }

    public void SetMode(bool npc, Func<int, int>? die = null)
    {
        NpcMode = npc;
        AttackRoll = DamageRoll = Injury = null;
        Mishap = null;
        RollError = null;
        if (npc)
            AutoRoll(die);
    }

    public void AutoRoll(Func<int, int>? die = null)
    {
        AttackRoll = DamageRoll = Injury = null;
        Mishap = null;
        RollError = null;
        die ??= sides => Random.Shared.Next(1, sides + 1);
        SetAttackRoll(die(6) + die(6), die);
        if (Outcome?.Hit != true)
            return;
        if (
            TryRollDamage(
                Weapon.Damage,
                Deadly ? WeaponQuality.DeadlyDie(die) : die,
                out var damage
            )
        )
            SetDamageRoll(damage);
        else
            RollError =
                $"Cannot roll damage expression '{Weapon.Damage}' automatically. Enter the damage roll manually.";
    }

    public void SetAttackRoll(int? roll, Func<int, int>? die = null)
    {
        if (roll.HasValue && roll is < 2 or > 12)
            throw new ArgumentException("Enter an attack roll from 2 to 12.");
        AttackRoll = roll;
        DamageRoll = null;
        Mishap = null;
        if (roll == 2 && Modifiers.Total < 6)
        {
            die ??= sides => Random.Shared.Next(1, sides + 1);
            var mishapRoll = die(6) + die(6);
            if (mishapRoll is < 2 or > 12)
                throw new ArgumentException("Mishap dice must produce a 2D roll.");
            Mishap = new(mishapRoll, mishapSkillDm, mishapIntelligenceDm);
        }
        Injury = Outcome?.Hit == false ? 0 : null;
    }

    public void SetDamageRoll(int? roll)
    {
        if (Outcome?.Hit != true)
            throw new ArgumentException("Roll a hit before entering damage.");
        if (roll is < 0 or > 1_000_000)
            throw new ArgumentException("Enter a nonnegative damage roll up to 1,000,000.");
        DamageRoll = roll;
        Injury = roll.HasValue ? Outcome!.CalculatedInjury : null;
    }

    public void SetInjury(int? injury)
    {
        if (injury is < 0 or > 1_000_000)
            throw new ArgumentException("Enter a nonnegative injury up to 1,000,000.");
        Injury = injury;
    }

    public static bool TryRollDamage(string expression, Func<int, int> die, out int damage)
    {
        damage = 0;
        var text = Regex.Replace(expression ?? "", @"\s+", "").ToUpperInvariant().Replace('−', '-');
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out damage))
            return damage is >= 0 and <= 1_000_000;
        var match = Regex.Match(
            text,
            @"^(?<dice>\d*)D(?<sides>\d+|D)?(?<bonus>[+-]\d+)?(?:(?:X|×|\*)(?<multiplier>\d+))?$"
        );
        if (!match.Success)
            return false;
        int Number(string group, int fallback) =>
            match.Groups[group].Length == 0
                ? fallback
                : int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
        try
        {
            var dice = Number("dice", 1);
            var destructive = match.Groups["sides"].Value == "D";
            var sides = destructive ? 6 : Number("sides", 6);
            if (dice is < 1 or > 1000 || sides is < 1 or > 1000)
                return false;
            var total = 0;
            for (var i = 0; i < dice; i++)
            {
                var value = die(sides);
                if (value < 1 || value > sides)
                    throw new ArgumentException("Die result is outside its range.");
                total = checked(total + value);
            }
            damage = Math.Max(
                0,
                checked(
                    (total + Number("bonus", 0)) * Number("multiplier", 1) * (destructive ? 10 : 1)
                )
            );
            return damage <= 1_000_000;
        }
        catch (Exception ex) when (ex is OverflowException or FormatException)
        {
            return false;
        }
    }
}

public sealed partial class Encounter
{
    public AttackResolution BeginAttack(
        int id,
        IReadOnlyList<SceneCombatant> entries,
        CombatLoadout? loadout,
        CombatLoadout? targetLoadout,
        IReadOnlyList<InjuryTolerance>? injuryTolerances = null,
        int targetIndex = 0
    )
    {
        var actor = RequireActor(id, entries);
        RequireUnresolved(id);
        var state = AttackStateFor(id, targetIndex);
        if (state.MajorAction is not ("Ranged Attack" or "Melee Attack"))
            throw new ArgumentException("Choose an attack first.");
        var target = entries.FirstOrDefault(e => e.Id == state.TargetId && e.Id != actor.Id);
        if (target is null)
            throw new ArgumentException("Choose a target before resolving the attack.");
        var modifiers = AttackModifierCalculator.Calculate(
            this,
            actor,
            entries,
            loadout,
            targetIndex,
            _ => targetLoadout
        )!;
        if (!modifiers.CanResolve)
            throw new ArgumentException(modifiers.UnavailableReason);
        if (state.SelectedHiding)
            throw new ArgumentException("Stop Hiding before making an attack.");
        var weapon =
            loadout?.WeaponFor(state)
            ?? (state.MajorAction == "Melee Attack" ? CombatLoadout.UnarmedWeapon : null)
            ?? throw new ArgumentException("Choose an equipped weapon for the attack.");
        // An improvised weapon rolls 1 less on each damage die, so the attack uses that expression.
        var attackWeapon = weapon.Equipment;
        if (weapon.SupportsQuality && weapon.Improvised)
        {
            attackWeapon = attackWeapon.Copy();
            attackWeapon.Damage = WeaponQuality.ImprovisedDamage(attackWeapon.Damage);
        }
        var defence = ActionFor(target.Id);
        var protectionParts = (
            targetLoadout?.ArmourProtectionPartsFor(
                weapon.Equipment,
                state.MajorAction == "Melee Attack"
            ) ?? []
        ).ToList();
        // RULES-ASSUMPTION: a Protection Augment is armour like any other layer: it adds to
        // Overall Protection against every kind of attack, before AP is taken off.
        foreach (var augment in AugmentRules.Protection(target.Augments))
            protectionParts.Add(new(augment.Dm, augment.Name));
        var selectedCover =
            state.TargetReaction == "Dive for Cover"
                ? state.TargetReactionCover
                : defence.CoverProtection;
        if (
            (defence.Hiding || state.TargetReaction == "Dive for Cover")
            && selectedCover is { } cover
        )
            protectionParts.Add(new(cover.Protection, cover.Name));
        var protection = protectionParts.Sum(part => part.Value);
        return new(
            actor,
            target,
            attackWeapon,
            modifiers,
            protection,
            MaximumHp(target),
            Hp(target),
            injuryTolerances,
            state.MajorAction == "Melee Attack",
            actor.IsAnimal ? 0 : Dm(Health(actor).Strength),
            // The listing leaves out parts that give no protection, such as an explicit 0.
            string.Join(
                ", ",
                protectionParts.Where(part => part.Value != 0).Select(part => part.Description)
            ),
            targetIndex,
            state.MajorAction == "Ranged Attack" && state.AutoAttack == "Burst"
                ? AutoFire.Score(weapon.Equipment.Traits)
                : 0,
            weapon.SupportsQuality && weapon.Deadly
        );
    }

    // Previews are transient until the GM confirms, and are cleared on cancellation.
    public void PreviewAttack(int id, AttackOutcome? outcome, int targetIndex = 0)
    {
        RequireUnresolved(id);
        actions[id] = ActionFor(id) with
        {
            AttackOutcome = outcome,
            PreviewTargetIndex = targetIndex,
        };
    }

    public void ApplyAttack(
        AttackResolution attack,
        IReadOnlyList<SceneCombatant> entries,
        bool smartTracker = false
    ) => ApplyAttacks([attack], entries, smartTracker);
}
