using System.Text.Json.Serialization;

namespace MTU.Core;

public sealed record EncounterSnapshot(
    bool Active,
    int Round,
    int? SelectedId,
    int EnemyTactics,
    Dictionary<int, int> Initiative,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        Dictionary<int, int>? HitPoints,
    Dictionary<int, int> Ambush,
    Dictionary<int, CombatHealth>? Attributes = null,
    Dictionary<int, CombatantActionState>? Actions = null,
    Dictionary<string, int>? AnimalTactics = null,
    bool EnemyAware = true,
    // False in encounters saved while initiative was the raw 2D + DM; Restore converts those.
    bool InitiativeIsEffect = false
);

public sealed record PlayerCombatant(
    int Id,
    int CharacterId,
    string Name,
    bool IsNpc,
    bool HasTokenImage,
    bool IsVisible,
    int? Initiative,
    double HealthWidth,
    string HealthColour,
    bool IsDead,
    bool IsCurrent,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CurrentHp,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CurrentStrength,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CurrentDexterity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CurrentEndurance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OriginalStrength,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OriginalDexterity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OriginalEndurance
);

public sealed partial class Encounter
{
    public Dictionary<int, int> Initiative { get; } = [];
    private readonly Dictionary<int, CombatHealth> attributes = [];
    private readonly Dictionary<int, int> ambush = [];
    public bool Active { get; private set; }
    public int Round { get; private set; }
    private int? selectedId;
    public int? SelectedId
    {
        get => selectedId;
        set
        {
            if (selectedId != value)
                ClearMovement(selectedId);
            selectedId = value;
        }
    }
    public int EnemyTactics { get; private set; }
    private readonly Dictionary<string, int> animalTactics = new(StringComparer.OrdinalIgnoreCase);
    private bool enemyAwareForEncounter = true;

    public static int Stat(SceneCombatant e, int i) =>
        e.Upp.Length > i
            ? Math.Max(
                0,
                "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ".IndexOf(char.ToUpperInvariant(e.Upp[i]))
            )
            : 0;

    public static int Dm(int value) =>
        value switch
        {
            0 => -3,
            <= 2 => -2,
            <= 5 => -1,
            <= 8 => 0,
            <= 11 => 1,
            <= 14 => 2,
            _ => 3,
        };

    public static int MaximumHp(SceneCombatant e) =>
        e.IsAnimal ? e.AnimalHits : Stat(e, 0) + Stat(e, 1) + Stat(e, 2);

    public static CombatHealth MaximumHealth(SceneCombatant e) =>
        e.IsAnimal ? new(0, 0, e.AnimalHits) : new(Stat(e, 0), Stat(e, 1), Stat(e, 2));

    // Saved health is read against the combatant's characteristics as they are now. A
    // characteristic lowered on the sheet since the health was saved caps the saved value, so
    // current STR, DEX and END never exceed the originals (the Cast View relies on this).
    public CombatHealth Health(SceneCombatant e) =>
        attributes.GetValueOrDefault(e.Id)?.Within(MaximumHealth(e)) ?? MaximumHealth(e);

    /// <summary>Takes the saved health of the given combatants from a stored encounter, leaving
    /// everything else as it is. Used after a character sheet change that moved saved health (an
    /// Augment for STR, DEX or END), so the open encounter doesn't write the old values back.</summary>
    public void ReloadHealth(EncounterSnapshot? saved, IEnumerable<int> ids)
    {
        if (saved?.Attributes is not { } stored)
            return;
        foreach (var id in ids)
            if (stored.TryGetValue(id, out var health))
                attributes[id] = health;
    }

    public int Hp(SceneCombatant e) => Health(e).Total;

    public bool IsDead(SceneCombatant e) => Hp(e) <= 0;

    public void SetHp(int id, int hp, IReadOnlyList<SceneCombatant> entries)
    {
        var entry =
            entries.FirstOrDefault(e => e.Id == id)
            ?? throw new ArgumentException("Choose a combatant in this scene.");
        attributes[id] = Health(entry).WithTotal(hp, MaximumHealth(entry));
        if (IsDead(entry))
            actions[id] = ClearTargets(ActionFor(id));
        if (!Active)
            return;
        if (SelectedId is null)
            SelectedId = Order(entries).FirstOrDefault(e => !IsDead(e))?.Id;
        else if (
            entries.FirstOrDefault(e => e.Id == SelectedId) is { } selected
            && IsDead(selected)
        )
            Next(entries);
        CaptureSelectedOrigin(entries);
    }

    public string HealthColour(SceneCombatant e) =>
        e.IsAnimal
            ? (
                Hp(e) > e.AnimalHits / 2.0 ? "green"
                : Hp(e) > e.AnimalHits / 4.0 ? "orange"
                : "red"
            )
        : Hp(e) > Stat(e, 0) + Stat(e, 1) ? "green"
        : Hp(e) > (Stat(e, 0) + Stat(e, 1)) / 2.0 ? "orange"
        : "red";

    public double HealthWidth(SceneCombatant e) =>
        Hp(e) <= 0 ? 100 : Math.Clamp(100.0 * Hp(e) / Math.Max(1, MaximumHp(e)), 0, 100);

    public IEnumerable<SceneCombatant> Order(IEnumerable<SceneCombatant> entries) =>
        entries
            .OrderByDescending(e => Initiative.GetValueOrDefault(e.Id))
            .ThenByDescending(e => Stat(e, 1))
            .ThenByDescending(e => Stat(e, 3))
            .ThenBy(e => e.IsNpc)
            .ThenBy(e => e.Id);

    /// <summary>
    /// Initiative is the Effect of a DEX or INT check: the 2D roll plus the better of the two DMs,
    /// minus the target of 8. Tactics and ambush modifiers are added separately.
    /// </summary>
    // RULES-ASSUMPTION: an animal has no DEX or INT, so its check is 2D plus its Fast Metabolism
    // trait and minus its Slow Metabolism trait.
    public static int InitiativeEffect(SceneCombatant entry, int roll) =>
        roll
        + (
            entry.IsAnimal
                ? AnimalCombat.InitiativeDm(entry)
                : Dm(Math.Max(Stat(entry, 1), Stat(entry, 3)))
        )
        - CheckTarget;

    private const int CheckTarget = 8;

    /// <summary>What a combatant's Initiative Augments add to its initiative. It is added when the
    /// encounter begins or the combatant joins, on top of the Effect: a Traveller's typed-in
    /// Effect leaves it out.</summary>
    public static int InitiativeAugmentDm(SceneCombatant entry) =>
        AugmentRules.InitiativeDm(entry.Augments);

    public static int? TravellerTacticsLevel(SceneCombatant entry) =>
        entry.MilitaryTactics is int military ? Math.Clamp(military, 0, 5)
        : entry.Tactics.HasValue ? 0
        : null;

    /// <summary>What a combatant's Skill Augments add to its Tactics (Military) check.</summary>
    public static int TacticsAugmentDm(SceneCombatant entry) =>
        AugmentRules.SkillDm(entry.Augments, "Tactics (Military)");

    // The DM of a side's leader on the Tactics check: skill level, the better of INT and EDU, and
    // any Skill Augment for Tactics (Military). Only called for a combatant that has Tactics.
    private static int TacticsDm(SceneCombatant entry) =>
        TravellerTacticsLevel(entry)!.Value
        + Dm(Math.Max(Stat(entry, 3), Stat(entry, 4)))
        + TacticsAugmentDm(entry);

    public static (IReadOnlyDictionary<int, int> Initiative, int Tactics) RollTravellers(
        IEnumerable<SceneCombatant> entries,
        bool aware,
        Func<int>? dice = null
    )
    {
        dice ??= () => Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7);
        var travellers = entries.Where(e => !e.IsNpc).ToArray();
        var rolls = travellers.ToDictionary(e => e.Id, e => InitiativeEffect(e, dice()));
        var leader = travellers
            .Where(e => TravellerTacticsLevel(e).HasValue)
            .OrderByDescending(TacticsDm)
            .FirstOrDefault();
        var tactics = aware && leader is not null ? dice() + TacticsDm(leader) - 8 : 0;
        return (rolls, tactics);
    }

    public void Begin(
        IReadOnlyList<SceneCombatant> entries,
        bool enemyAware,
        bool travellersAware,
        int tactics,
        IReadOnlyDictionary<int, int> rolls,
        Func<int>? dice = null
    )
    {
        dice ??= () => Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7);
        Initiative.Clear();
        ambush.Clear();
        ResetTurnActions();
        var leader = entries
            .Where(e => e.IsNpc && !e.IsAnimal && TravellerTacticsLevel(e).HasValue)
            .OrderByDescending(TacticsDm)
            .FirstOrDefault();
        EnemyTactics = enemyAware && leader is not null ? dice() + TacticsDm(leader) - 8 : 0;
        enemyAwareForEncounter = enemyAware;
        animalTactics.Clear();
        var speciesTactics = entries
            .Where(e => e.IsAnimal)
            .GroupBy(e => e.AnimalName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var rank = AnimalCombat.TacticsRank(g);
                    return enemyAware && rank.HasValue ? dice() + rank.Value - 8 : 0;
                },
                StringComparer.OrdinalIgnoreCase
            );
        foreach (var pair in speciesTactics)
            animalTactics[pair.Key] = pair.Value;
        foreach (var e in entries)
        {
            var aware = e.IsNpc ? enemyAware : travellersAware;
            ambush[e.Id] =
                enemyAware == travellersAware ? 0
                : aware ? 6
                : -6;
            // A Traveller's number comes from the Pre-engagement dialog and is already an Effect.
            var roll =
                e.IsNpc || e.IsAnimal ? InitiativeEffect(e, dice()) : rolls.GetValueOrDefault(e.Id);
            Initiative[e.Id] =
                roll
                + InitiativeAugmentDm(e)
                + ambush[e.Id]
                + (
                    e.IsAnimal ? animalTactics.GetValueOrDefault(e.AnimalName)
                    : e.IsNpc ? EnemyTactics
                    : travellersAware ? tactics
                    : 0
                );
        }
        Active = true;
        Round = 1;
        SelectedId = Order(entries).FirstOrDefault(e => !IsDead(e))?.Id;
        foreach (var entry in entries)
            EnsureTurnOrigin(entry.Id, entries, true);
    }

    public void AddCombatant(
        SceneCombatant entry,
        IReadOnlyList<SceneCombatant> entries,
        Func<int>? dice = null
    )
    {
        if (!Active || !entry.IsNpc || !entries.Any(e => e.Id == entry.Id))
            throw new ArgumentException("Choose an NPC or Animal joining this encounter.");
        if (Initiative.ContainsKey(entry.Id))
            return;
        dice ??= () => Random.Shared.Next(1, 7) + Random.Shared.Next(1, 7);
        var tactics = EnemyTactics;
        if (entry.IsAnimal)
        {
            if (!animalTactics.TryGetValue(entry.AnimalName, out tactics))
            {
                var rank = AnimalCombat.TacticsRank(
                    entries.Where(e =>
                        e.IsAnimal
                        && e.AnimalName.Equals(entry.AnimalName, StringComparison.OrdinalIgnoreCase)
                    )
                );
                tactics = enemyAwareForEncounter && rank.HasValue ? dice() + rank.Value - 8 : 0;
                animalTactics[entry.AnimalName] = tactics;
            }
        }
        Initiative[entry.Id] =
            InitiativeEffect(entry, dice()) + InitiativeAugmentDm(entry) + tactics;
        ambush[entry.Id] = 0;
        EnsureTurnOrigin(entry.Id, entries, true);
        if (SelectedId is null && !IsDead(entry))
            SelectedId = entry.Id;
    }

    public int SpeedFor(SceneCombatant entry) =>
        AnimalCombat.Speed(entry, ActionFor(entry.Id).SelectedFlying);

    public void Next(IReadOnlyList<SceneCombatant> entries)
    {
        ClearMovement(SelectedId);
        if (SelectedId is int completed)
            actions[completed] = ActionFor(completed) with { ReactionCount = 0 };
        var order = Order(entries).ToList();
        if (!order.Any(e => !IsDead(e)))
        {
            SelectedId = null;
            return;
        }
        if (SelectedId is null)
        {
            SelectedId = order.First(e => !IsDead(e)).Id;
            CaptureSelectedOrigin(entries, true);
            return;
        }
        var index = order.FindIndex(e => e.Id == SelectedId);
        var next = order.Skip(index + 1).FirstOrDefault(e => !IsDead(e));
        if (next is not null)
        {
            SelectedId = next.Id;
            CaptureSelectedOrigin(entries, true);
            return;
        }
        if (Round == 1)
            foreach (var id in Initiative.Keys)
                Initiative[id] -= ambush.GetValueOrDefault(id);
        Round++;
        SelectedId = Order(entries).First(e => !IsDead(e)).Id;
        CaptureSelectedOrigin(entries, true);
    }

    public IReadOnlyList<PlayerCombatant> PlayerTracker(IReadOnlyList<SceneCombatant> entries)
    {
        IEnumerable<SceneCombatant> ordered = Active ? Order(entries) : entries;
        return ordered
            .Where(e => e.IsVisible)
            .Select(e => new PlayerCombatant(
                e.Id,
                e.CharacterId,
                e.Name,
                e.IsNpc,
                e.HasTokenImage,
                true,
                Active ? Initiative.GetValueOrDefault(e.Id) : null,
                HealthWidth(e),
                HealthColour(e),
                IsDead(e),
                SelectedId == e.Id && !IsDead(e),
                e.IsNpc ? null : Hp(e),
                e.IsNpc ? null : Health(e).Strength,
                e.IsNpc ? null : Health(e).Dexterity,
                e.IsNpc ? null : Health(e).Endurance,
                e.IsNpc ? null : Stat(e, 0),
                e.IsNpc ? null : Stat(e, 1),
                e.IsNpc ? null : Stat(e, 2)
            ))
            .ToArray();
    }

    public EncounterSnapshot Snapshot() =>
        new(
            Active,
            Round,
            SelectedId,
            EnemyTactics,
            new(Initiative),
            null,
            new(ambush),
            new(attributes),
            new(actions),
            new(animalTactics, StringComparer.OrdinalIgnoreCase),
            enemyAwareForEncounter,
            InitiativeIsEffect: true
        );

    public void Restore(EncounterSnapshot state, IReadOnlyList<SceneCombatant> entries)
    {
        animalTactics.Clear();
        foreach (var pair in state.AnimalTactics ?? [])
            animalTactics[pair.Key] = pair.Value;
        enemyAwareForEncounter = state.EnemyAware;
        var ids = entries.Select(e => e.Id).ToHashSet();
        actions.Clear();
        foreach (var pair in state.Actions ?? [])
            if (ids.Contains(pair.Key))
                actions[pair.Key] = NormalizeActions(
                    pair.Value with
                    {
                        Speed = AnimalCombat.Speed(
                            entries.First(e => e.Id == pair.Key),
                            pair.Value.SelectedFlying
                        ),
                        SpeedBurstLimit = SpeedBurstLimitFor(entries.First(e => e.Id == pair.Key)),
                    }
                ) with
                {
                    ExtraTargets = pair
                        .Value.ExtraTargets?.Select(t =>
                            t.TargetId is int targetId && ids.Contains(targetId)
                                ? t
                                : new AutoAttackTarget()
                        )
                        .ToArray(),
                    TargetId =
                        pair.Value.TargetId is int target && ids.Contains(target) ? target : null,
                    TargetTagged =
                        pair.Value.TargetTagged
                        && pair.Value.TargetId is int taggedTarget
                        && ids.Contains(taggedTarget),
                    TargetHasBeenHit =
                        pair.Value.TargetHasBeenHit
                        && pair.Value.TargetId is int hitTarget
                        && ids.Contains(hitTarget),
                };
        Initiative.Clear();
        attributes.Clear();
        ambush.Clear();
        // An encounter saved before initiative became an Effect holds 2D + DM for everyone. Taking
        // the check target off each keeps the order and puts later joiners on the same scale.
        var legacyOffset = state.InitiativeIsEffect ? 0 : CheckTarget;
        foreach (var pair in state.Initiative.Where(p => ids.Contains(p.Key)))
            Initiative[pair.Key] = pair.Value - legacyOffset;
        foreach (var entry in entries)
        {
            if (state.Attributes?.TryGetValue(entry.Id, out var health) == true)
                attributes[entry.Id] = health;
            else if (state.HitPoints?.TryGetValue(entry.Id, out var hp) == true)
                attributes[entry.Id] = MaximumHealth(entry).WithTotal(hp, MaximumHealth(entry));
        }
        foreach (var pair in state.Ambush.Where(p => ids.Contains(p.Key)))
            ambush[pair.Key] = pair.Value;
        Active = state.Active;
        Round = state.Active ? Math.Max(1, state.Round) : 0;
        EnemyTactics = state.EnemyTactics;
        selectedId =
            state.SelectedId is int id && entries.Any(e => e.Id == id && (!Active || !IsDead(e)))
                ? id
            : Active ? Order(entries).FirstOrDefault(e => !IsDead(e))?.Id
            : null;
        if (Active)
            foreach (var entry in entries)
                EnsureTurnOrigin(entry.Id, entries);
    }

    public void Exit(IReadOnlyList<SceneCombatant>? entries = null)
    {
        ResetTurnActions();
        foreach (var id in actions.Keys.ToArray())
        {
            var state = ClearTargets(ActionFor(id));
            var entry = entries?.FirstOrDefault(e => e.Id == id);
            var alive = entry is not null
                ? !IsDead(entry)
                : !attributes.TryGetValue(id, out var health) || health.Total > 0;
            if (alive && !state.Unconscious)
                state = state with
                {
                    Stance = "Standing",
                    PendingStance = null,
                    BehindCover = false,
                    Hiding = false,
                    PendingBehindCover = null,
                    PendingHiding = null,
                };
            actions[id] = state;
        }
        Active = false;
        Round = 0;
        SelectedId = null;
        Initiative.Clear();
        ambush.Clear();
    }
}
