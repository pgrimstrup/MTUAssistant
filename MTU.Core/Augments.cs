namespace MTU.Core;

/// <summary>What an Augment's DM applies to.</summary>
public enum AugmentType
{
    /// <summary>Added to a characteristic score (Target is STR, DEX, END, INT, EDU, SOC or
    /// PSI).</summary>
    Attribute,

    /// <summary>Added to checks made with a skill (Target is the skill, with or without a
    /// speciality).</summary>
    Skill,

    /// <summary>Added to the Initiative check.</summary>
    Initiative,

    /// <summary>Added to every attack roll.</summary>
    Combat,

    /// <summary>Added to the character's armour against every attack. Protection Augments stack
    /// with each other and with worn armour. This replaced the Natural DR of a character.</summary>
    Protection,
}

/// <summary>The conditions under which an Augment gives nothing. A set of flags, so more can be
/// added and combined later; None means the Augment is always effective.</summary>
[Flags]
public enum AugmentExceptions
{
    None = 0,

    /// <summary>Not effective on a Ranged Attack that has an Aim bonus.</summary>
    Aiming = 1,
}

/// <summary>One Augment of a Traveller or NPC: a named DM for a characteristic, a skill, Initiative
/// or attack rolls, or an amount of Protection. Target is the characteristic label or the skill
/// name, and empty otherwise.</summary>
public sealed record Augment(
    int Id,
    int CharacterId,
    string Name,
    AugmentType Type,
    string Target,
    int Dm,
    AugmentExceptions Exceptions = AugmentExceptions.None
);

public static class AugmentRules
{
    /// <summary>The largest DM an Augment may give, either way.</summary>
    public const int MaximumDm = 20;

    /// <summary>What an Attribute Augment can be for: the six characteristics of the UPP, then
    /// PSI, which is stored apart from it.</summary>
    public static IReadOnlyList<string> AttributeTargets { get; } =
    [.. CharacteristicProfile.Labels, CharacteristicProfile.PsiLabel];

    public static string TypeLabel(AugmentType type) =>
        type switch
        {
            AugmentType.Attribute => "Attribute",
            AugmentType.Skill => "Skill",
            AugmentType.Initiative => "Initiative",
            AugmentType.Protection => "Protection",
            _ => "Combat DM",
        };

    public static string ExceptionsLabel(AugmentExceptions exceptions) =>
        exceptions == AugmentExceptions.None ? "None" : exceptions.ToString();

    /// <summary>What the Augment changes, for the Augments table: "STR", "Gun Combat (Energy)",
    /// "Initiative" or "Attack rolls".</summary>
    public static string AppliesTo(Augment augment) =>
        augment.Type switch
        {
            AugmentType.Attribute or AugmentType.Skill => augment.Target,
            AugmentType.Initiative => "Initiative",
            AugmentType.Protection => "Armour",
            _ => "Attack rolls",
        };

    /// <summary>Checks an Augment and returns it tidied: trimmed name, a characteristic label in
    /// capitals, a catalogued skill in its catalogue spelling, and no target for Initiative or
    /// Combat DM.</summary>
    public static Augment Validate(Augment augment)
    {
        var name = augment.Name?.Trim() ?? "";
        if (name.Length is 0 or > 120)
            throw new ArgumentException("Enter an Augment name of up to 120 characters.");
        if (!Enum.IsDefined(augment.Type))
            throw new ArgumentException("Choose an Augment type.");
        if (augment.Dm is < -MaximumDm or > MaximumDm)
            throw new ArgumentException($"The DM must be between -{MaximumDm} and +{MaximumDm}.");
        if (augment.Type == AugmentType.Protection && augment.Dm < 0)
            throw new ArgumentException("Protection must be zero or greater.");
        if ((augment.Exceptions & ~AugmentExceptions.Aiming) != 0)
            throw new ArgumentException("Choose an exception from the list.");
        var target = augment.Target?.Trim() ?? "";
        switch (augment.Type)
        {
            case AugmentType.Attribute:
                target =
                    AttributeTargets.FirstOrDefault(label =>
                        label.Equals(target, StringComparison.OrdinalIgnoreCase)
                    ) ?? throw new ArgumentException("Choose the attribute this Augment affects.");
                break;
            case AugmentType.Skill:
                if (target.Length is 0 or > 120)
                    throw new ArgumentException("Choose the skill this Augment affects.");
                var (skill, speciality) = SkillRules.Split(target);
                var catalogued = CharacterSkillCatalogue.Find(skill)?.Name ?? skill;
                target = speciality is null ? catalogued : $"{catalogued} ({speciality})";
                break;
            default:
                target = "";
                break;
        }
        // Protection is always effective: aiming is something the attacker does.
        return augment with
        {
            Name = name,
            Target = target,
            Exceptions =
                augment.Type == AugmentType.Protection
                    ? AugmentExceptions.None
                    : augment.Exceptions,
        };
    }

    /// <summary>False while the Augment is switched off by one of its exceptions. Aiming is the
    /// only one: a Ranged Attack that has an Aim bonus.</summary>
    public static bool Effective(Augment augment, bool aiming) =>
        !(aiming && augment.Exceptions.HasFlag(AugmentExceptions.Aiming));

    /// <summary>True when a Skill Augment covers a check made with the given skill. An Augment for
    /// a skill with no speciality covers every speciality of it ("Gun Combat" covers Gun Combat
    /// (Slug)); one with a speciality covers that speciality only.</summary>
    public static bool AppliesToSkill(Augment augment, string? skill)
    {
        if (augment.Type != AugmentType.Skill || string.IsNullOrWhiteSpace(skill))
            return false;
        var own = SkillRules.Split(augment.Target);
        var used = SkillRules.Split(skill);
        return own.Base.Equals(used.Base, StringComparison.OrdinalIgnoreCase)
            && (
                own.Speciality is null
                || own.Speciality.Equals(used.Speciality, StringComparison.OrdinalIgnoreCase)
            );
    }

    /// <summary>The total DM the Skill Augments give a check made with the skill.</summary>
    public static int SkillDm(IEnumerable<Augment>? augments, string? skill, bool aiming = false) =>
        (augments ?? [])
            .Where(a => AppliesToSkill(a, skill) && Effective(a, aiming))
            .Sum(a => a.Dm);

    /// <summary>The total DM the Initiative Augments give the Initiative check.</summary>
    public static int InitiativeDm(IEnumerable<Augment>? augments) =>
        (augments ?? []).Where(a => a.Type == AugmentType.Initiative).Sum(a => a.Dm);

    /// <summary>The Protection Augments that give something, in the order given. Each is its own
    /// part of a target's Overall Protection, so they stack.</summary>
    public static IReadOnlyList<Augment> Protection(IEnumerable<Augment>? augments) =>
        (augments ?? []).Where(a => a.Type == AugmentType.Protection && a.Dm != 0).ToArray();

    /// <summary>What the Attribute Augments add to each characteristic score, in profile order
    /// (STR, DEX, END, INT, EDU, SOC). With onlyExcepted, only the Augments that an exception
    /// can switch off.</summary>
    public static int[] AttributeBonus(IEnumerable<Augment>? augments, bool onlyExcepted = false)
    {
        var bonus = new int[CharacteristicProfile.Labels.Count];
        foreach (var augment in augments ?? [])
        {
            if (augment.Type != AugmentType.Attribute)
                continue;
            if (onlyExcepted && augment.Exceptions == AugmentExceptions.None)
                continue;
            for (var i = 0; i < bonus.Length; i++)
                if (
                    CharacteristicProfile
                        .Labels[i]
                        .Equals(augment.Target, StringComparison.OrdinalIgnoreCase)
                )
                    bonus[i] += augment.Dm;
        }
        return bonus;
    }

    /// <summary>What the Attribute Augments for PSI add to it. PSI is not part of the UPP, so it
    /// is not in AttributeBonus.</summary>
    public static int PsiBonus(IEnumerable<Augment>? augments) =>
        (augments ?? [])
            .Where(a =>
                a.Type == AugmentType.Attribute
                && a.Target.Equals(
                    CharacteristicProfile.PsiLabel,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            .Sum(a => a.Dm);

    /// <summary>PSI with its Augments, kept within 0 to 33. A character with no PSI still has
    /// none: an Augment adds to PSI, it does not grant it.</summary>
    public static int? EffectivePsi(int? psi, IEnumerable<Augment>? augments) =>
        psi is int score ? EffectiveScore(score, PsiBonus(augments)) : null;

    /// <summary>A score with its Augments, kept within what a profile can hold.</summary>
    public static int EffectiveScore(int score, int bonus) =>
        Math.Clamp(score + bonus, 0, CharacteristicProfile.MaxScore);

    /// <summary>The UPP with the Attribute Augments added to its scores. A score that is not
    /// recorded stays unrecorded, and a UPP no Augment changes is returned as it was stored.</summary>
    public static string EffectiveUpp(string? upp, IEnumerable<Augment>? augments)
    {
        var stored = upp ?? "";
        var bonus = AttributeBonus(augments);
        var (scores, extra) = CharacteristicProfile.Split(stored);
        var changed = false;
        for (var i = 0; i < scores.Length; i++)
        {
            if (scores[i] is not int score || bonus[i] == 0)
                continue;
            var effective = EffectiveScore(score, bonus[i]);
            changed |= effective != score;
            scores[i] = effective;
        }
        return changed ? CharacteristicProfile.Join(scores, extra) : stored;
    }

    /// <summary>The full STR, DEX and END of a character with its Augments, as the Combat Tracker
    /// counts them: an unrecorded score is 0.</summary>
    public static CombatHealth MaximumHealth(string? upp, IEnumerable<Augment>? augments)
    {
        var (scores, _) = CharacteristicProfile.Split(EffectiveUpp(upp, augments));
        return new(scores[0] ?? 0, scores[1] ?? 0, scores[2] ?? 0);
    }
}
