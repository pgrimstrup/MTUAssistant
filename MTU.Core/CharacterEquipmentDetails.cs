namespace MTU.Core;

/// <summary>Quantity, accessories and quality belong to a character's equipment, not the shared
/// catalogue.</summary>
public sealed class CharacterEquipmentDetails
{
    public EquipmentItem Equipment { get; init; } = new();
    public int Quantity { get; set; } = 1;
    public bool Equipped { get; set; }

    // Accessories, for ranged weapons.
    public bool Scope { get; set; }
    public bool LaserSight { get; set; }
    public bool HolographicSight { get; set; }
    public bool Phud { get; set; }
    public bool SmartTracker { get; set; }
    public bool XRayOutliningAid { get; set; }
    public bool Bipod { get; set; }
    public bool Gyrostabiliser { get; set; }
    public bool GyrostabiliserRig { get; set; }
    public bool ShoulderStock { get; set; }

    // Quality, for any weapon. Long Range needs a ranged one.
    public bool Accurate { get; set; }
    public bool Deadly { get; set; }
    public bool LongRange { get; set; }
    public bool Improvised { get; set; }

    public bool SupportsAttachments =>
        Equipment.Kind == EquipmentKind.Weapon && Equipment.Range > 0;
    public bool SupportsQuality => Equipment.Kind == EquipmentKind.Weapon;
    public bool IntelligentWeapon => SupportsAttachments && SmartTracker;

    public CharacterEquipmentDetails Copy() => (CharacterEquipmentDetails)MemberwiseClone();

    /// <summary>The ticked accessories, or nothing for a weapon that can't take them.</summary>
    public string AttachmentSummary =>
        SupportsAttachments ? Summarise(WeaponOptions.Accessories) : "";

    /// <summary>The ticked quality options, or nothing for an item that can't take them.</summary>
    public string QualitySummary =>
        SupportsQuality ? Summarise(WeaponOptions.Quality.Where(o => o.Available(this))) : "";

    /// <summary>Accessories then quality, as shown under a weapon's traits.</summary>
    public string OptionsSummary =>
        string.Join(
            ", ",
            new[] { AttachmentSummary, QualitySummary }.Where(text => text.Length > 0)
        );

    private string Summarise(IEnumerable<WeaponOption> options) =>
        string.Join(", ", options.Where(o => o.Get(this)).Select(o => o.Summary));
}

/// <summary>One tick box of the weapon options dialog: its label, the tooltip describing what the
/// app does with it, and the flag it sets.</summary>
public sealed record WeaponOption(
    string Label,
    string Summary,
    string Description,
    Func<CharacterEquipmentDetails, bool> Get,
    Action<CharacterEquipmentDetails, bool> Set,
    bool RangedOnly = true
)
{
    public bool Available(CharacterEquipmentDetails details) =>
        RangedOnly ? details.SupportsAttachments : details.SupportsQuality;
}

/// <summary>The options a character's weapon can carry, in the order the dialog lists them. The
/// descriptions are the dialog's tooltips, so they say what the app does, in a line or two.</summary>
public static class WeaponOptions
{
    public static IReadOnlyList<WeaponOption> Accessories { get; } =
    [
        new(
            "Scope",
            "Scope",
            "Lifts the Extreme Range limit beyond 100 m when the shooter has aimed. No effect with Burst or Full Auto.",
            d => d.Scope,
            (d, value) => d.Scope = value
        ),
        new(
            "Laser Sights",
            "Laser Sights",
            "DM+1 to attacks at under 50 m, aimed or not.",
            d => d.LaserSight,
            (d, value) => d.LaserSight = value
        ),
        new(
            "Holographic Sights",
            "Holographic Sights",
            "Counts as a Scope, and gives DM+1 to attacks at 50 m or more.",
            d => d.HolographicSight,
            (d, value) => d.HolographicSight = value
        ),
        new(
            "Personal Heads-up Display (P-HUD)",
            "P-HUD",
            "DM+1 to ranged attacks at any range.",
            d => d.Phud,
            (d, value) => d.Phud = value
        ),
        new(
            "Smart Tracker",
            "Smart Tracker (Intelligent Weapon)",
            "Adds the Tag Target action: tag a target this weapon has hit for DM+2 against it next round. Includes Intelligent Weapon.",
            d => d.SmartTracker,
            (d, value) => d.SmartTracker = value
        ),
        new(
            "X-Ray Outlining Aid",
            "X-Ray Outlining Aid",
            "Cancels the DM-2 for a target behind cover or Hiding. The cover still adds its Protection.",
            d => d.XRayOutliningAid,
            (d, value) => d.XRayOutliningAid = value
        ),
        new(
            "Bipod",
            "Bipod",
            "Ignores the Bulky and Very Bulky DMs. Untick it while the bipod is not set up.",
            d => d.Bipod,
            (d, value) => d.Bipod = value
        ),
        new(
            "Gyrostabiliser",
            "Gyrostabiliser",
            "Removes the Bulky DM. It does not help a Very Bulky weapon.",
            d => d.Gyrostabiliser,
            (d, value) => d.Gyrostabiliser = value
        ),
        new(
            "Gyro-stabiliser Rig",
            "Gyro-stabiliser Rig",
            "A worn rig that carries the weapon: removes the Bulky and Very Bulky DMs.",
            d => d.GyrostabiliserRig,
            (d, value) => d.GyrostabiliserRig = value
        ),
        new(
            "Shoulder Stock",
            "Shoulder Stock",
            "Short, Medium and Long range reach 25% further. Extreme range stays where it was.",
            d => d.ShoulderStock,
            (d, value) => d.ShoulderStock = value
        ),
    ];

    public static IReadOnlyList<WeaponOption> Quality { get; } =
    [
        new(
            "Accurate",
            "Accurate",
            "Finely made: DM+1 to attack rolls.",
            d => d.Accurate,
            (d, value) => d.Accurate = value,
            RangedOnly: false
        ),
        new(
            "Deadly",
            "Deadly",
            "Finely made: damage dice showing 1 or 2 count as 3. Applied to dice the app rolls, and shown as a reminder when the dice are typed in.",
            d => d.Deadly,
            (d, value) => d.Deadly = value,
            RangedOnly: false
        ),
        new(
            "Long Range",
            "Long Range",
            "Finely made: the weapon's Range is 50% longer.",
            d => d.LongRange,
            (d, value) => d.LongRange = value
        ),
        new(
            "Improvised",
            "Improvised",
            "An improvised weapon: DM-1 to attack rolls and -1 on each damage die.",
            d => d.Improvised,
            (d, value) => d.Improvised = value,
            RangedOnly: false
        ),
    ];

    public static IEnumerable<WeaponOption> All => Accessories.Concat(Quality);

    /// <summary>Unticks every option the item can't take, such as accessories on a melee weapon.</summary>
    public static void ClearUnsupported(CharacterEquipmentDetails details)
    {
        foreach (var option in All.Where(o => !o.Available(details)))
            option.Set(details, false);
    }
}
