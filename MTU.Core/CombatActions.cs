using System.Text.Json.Serialization;

namespace MTU.Core;

public sealed record CombatantActionState(
    string? Action = null,
    int? TargetId = null,
    string Stance = "Standing",
    double? MovementDiameter = null,
    int? RangeColumn = null,
    int? RangeRow = null,
    string RangeColour = "#87cefa",
    IReadOnlyList<string>? MinorActions = null,
    string? MajorAction = null,
    int AimSelections = 0,
    int MoveSelections = 0,
    int CarriedAimBonus = 0,
    IReadOnlyList<string>? BeforeMajorActions = null,
    IReadOnlyList<string>? AfterMajorActions = null,
    int? TurnOriginColumn = null,
    int? TurnOriginRow = null,
    string TargetReaction = "None",
    int ReactionCount = 0,
    int? ReactionColumn = null,
    int? ReactionRow = null,
    string? PendingStance = null,
    string? TargetReactionStance = null,
    bool ActionsResolved = false,
    int? ResolvedAimBonus = null,
    bool BehindCover = false,
    bool Hiding = false,
    bool TargetTagged = false,
    bool? PendingBehindCover = null,
    bool? PendingHiding = null,
    bool Elevated = false,
    bool? PendingElevated = null,
    bool TargetHasBeenHit = false,
    AttackModifierSummary? ResolvedAttackModifiers = null,
    CombatCover? CoverProtection = null,
    CombatCover? PendingCoverProtection = null,
    bool HasPendingCoverProtection = false,
    AttackOutcome? AttackOutcome = null,
    bool Unconscious = false,
    int Speed = 6,
    bool AutomaticMove = false,
    string AutoAttack = "Single",
    int AutoScore = 0,
    IReadOnlyList<AutoAttackTarget>? ExtraTargets = null,
    IReadOnlyList<TargetAttackResult>? AutoAttackResults = null,
    CombatCover? TargetReactionCover = null,
    int PreviewTargetIndex = 0,
    bool Flying = false,
    bool? PendingFlying = null,
    int? NaturalAttackId = null,
    bool SpeedBurst = false,
    int SpeedBurstLimit = 0,
    int SpeedBurstsUsed = 0,
    // A minor action chosen in the Major Action row (three minor actions and no major).
    string? MiddleMinorAction = null,
    // The rows (1-3) that dragging the token set to Move, so dragging back clears them again.
    IReadOnlyList<int>? AutomaticMoveRows = null
)
{
    [JsonIgnore]
    public bool AutomaticFire =>
        MajorAction == "Ranged Attack" && AutoAttack is "Burst" or "Full Auto";

    [JsonIgnore]
    public bool FullAuto => MajorAction == "Ranged Attack" && AutoAttack == "Full Auto";

    [JsonIgnore]
    public IReadOnlyList<AutoAttackTarget> AttackTargets =>
        new[]
        {
            new AutoAttackTarget(
                TargetId,
                TargetReaction,
                TargetReactionStance,
                ReactionColumn,
                ReactionRow,
                TargetReactionCover
            ),
        }
            .Concat(AutoAttack == "Full Auto" ? ExtraTargets ?? [] : [])
            .ToArray();

    [JsonIgnore]
    public IReadOnlyList<int> TargetIds =>
        AttackTargets
            .Where(t => t.TargetId.HasValue)
            .Select(t => t.TargetId!.Value)
            .Distinct()
            .ToArray();

    // The minor actions taken before the major action (column 1) or after it (column 3), in
    // order. A minor action in the Major Action row counts as before: there is no major then.
    public IReadOnlyList<string> ColumnActions(int column)
    {
        if (column == 3)
            return AfterMajorActions ?? [];
        var before =
            BeforeMajorActions
            ?? (MinorActions ?? [])
                .Concat(Enumerable.Repeat("Aim", AimSelections))
                .Concat(Enumerable.Repeat("Move", MoveSelections))
                .ToArray();
        return MiddleMinorAction is null ? before : [.. before, MiddleMinorAction];
    }

    /// <summary>The action chosen in a row of the panel: 1 Minor Before, 2 Major Action (a major
    /// action, or a minor one taken in its place), 3 Minor After. Null when nothing is chosen.</summary>
    public string? RowAction(int row) =>
        row switch
        {
            1 => BeforeMajorActions?.FirstOrDefault(),
            2 => MajorAction ?? MiddleMinorAction,
            3 => AfterMajorActions?.FirstOrDefault(),
            _ => null,
        };

    /// <summary>Whether a row can be changed. With a major action only one minor action is
    /// taken, so choosing it in one minor row closes the other.</summary>
    public bool RowEnabled(int row) =>
        !ActionsResolved
        && row is 1 or 2 or 3
        && (row == 2 || MajorAction is null || RowAction(row == 1 ? 3 : 1) is null);

    /// <summary>The action the "+" button of a row would copy from the row above, or null when
    /// there is nothing to copy or the row is closed. Only minor actions are copied.</summary>
    public string? CopyableAction(int row) =>
        row is 2 or 3
        && RowEnabled(row)
        && RowAction(row - 1) is { } action
        && CombatActionChoices.Minor.Contains(action)
            ? action
            : null;

    public CombatantActionState WithRows(string? before, string? middle, string? after)
    {
        var major = CombatActionChoices.Major.Contains(middle) ? middle : null;
        var minors = new[] { before, major is null ? middle : null, after }
            .OfType<string>()
            .ToArray();
        return this with
        {
            BeforeMajorActions = before is null ? [] : [before],
            MajorAction = major,
            MiddleMinorAction = major is null ? middle : null,
            AfterMajorActions = after is null ? [] : [after],
            MinorActions = minors.Where(a => a is not ("Aim" or "Move")).ToArray(),
            AimSelections = minors.Count(a => a == "Aim"),
            MoveSelections = minors.Count(a => a == "Move"),
        };
    }

    /// <summary>Clears every row whose action matches.</summary>
    public CombatantActionState Without(Func<string, bool> remove)
    {
        string? Keep(int row) => RowAction(row) is { } action && !remove(action) ? action : null;
        return WithRows(Keep(1), Keep(2), Keep(3));
    }

    private static int AimAfter(int bonus, IEnumerable<string> sequence)
    {
        foreach (var action in sequence)
            bonus = action == "Aim" ? Math.Min(6, bonus + 1) : 0;
        return bonus;
    }

    [JsonIgnore]
    public int AimBeforeMajor => AimAfter(CarriedAimBonus, ColumnActions(1));

    [JsonIgnore]
    public int RangedAimBonus =>
        MajorAction == "Ranged Attack" && !AutomaticFire ? AimBeforeMajor : 0;

    [JsonIgnore]
    public int AimBonus =>
        AimAfter(
            AimAfter(AimBeforeMajor, MajorAction is null ? [] : new[] { MajorAction }),
            ColumnActions(3)
        );

    [JsonIgnore]
    public int MinorCount => ColumnActions(1).Count + ColumnActions(3).Count;

    public bool IsSelected(string action) =>
        MajorAction == action
        || ColumnActions(1).Contains(action)
        || ColumnActions(3).Contains(action);

    [JsonIgnore]
    public bool NeedsTarget =>
        IsSelected("Aim")
        || IsSelected("Tag Target")
        || MajorAction is "Melee Attack" or "Ranged Attack";

    [JsonIgnore]
    public bool NeedsStance => IsSelected("Change Stance");

    [JsonIgnore]
    public bool NeedsReaction => MajorAction is "Melee Attack" or "Ranged Attack";

    [JsonIgnore]
    public bool IsDive => TargetReaction is "Dive for Cover" or "Dive for Prone";

    [JsonIgnore]
    public string SelectedStance => PendingStance ?? Stance;

    [JsonIgnore]
    public bool SelectedBehindCover => PendingBehindCover ?? BehindCover;

    [JsonIgnore]
    public bool SelectedHiding => PendingHiding ?? Hiding;

    [JsonIgnore]
    public bool HasPendingStatus =>
        PendingBehindCover.HasValue
        || PendingHiding.HasValue
        || PendingElevated.HasValue
        || PendingFlying.HasValue
        || HasPendingCoverProtection;

    [JsonIgnore]
    public CombatCover? SelectedCoverProtection =>
        HasPendingCoverProtection ? PendingCoverProtection : CoverProtection;

    [JsonIgnore]
    public int EffectiveCoverProtection =>
        SelectedHiding ? SelectedCoverProtection?.Protection ?? 0 : 0;

    [JsonIgnore]
    public bool SelectedElevated => PendingElevated ?? Elevated;

    [JsonIgnore]
    public bool SelectedFlying => PendingFlying ?? Flying;

    [JsonIgnore]
    public int MoveCount =>
        Math.Min(3, ColumnActions(1).Concat(ColumnActions(3)).Count(a => a == "Move"));

    // Speed bursts left before this turn's unresolved Move actions are counted.
    [JsonIgnore]
    public int SpeedBurstsRemaining => Math.Max(0, SpeedBurstLimit - SpeedBurstsUsed);

    // Move actions this turn that use a speed burst (double Speed) when resolved.
    [JsonIgnore]
    public int PendingSpeedBursts =>
        SpeedBurst && !ActionsResolved ? Math.Min(MoveCount, SpeedBurstsRemaining) : 0;

    // Speed bursts still available after this turn's selected Move actions.
    [JsonIgnore]
    public int SpeedBurstsAvailable => SpeedBurstsRemaining - PendingSpeedBursts;

    [JsonIgnore]
    public string MinorSummary => string.Join(" → ", ColumnActions(1).Concat(ColumnActions(3)));

    [JsonIgnore]
    public string SequenceSummary =>
        string.Join(
            " → ",
            ColumnActions(1)
                .Concat(MajorAction is null ? [] : new[] { MajorAction })
                .Concat(ColumnActions(3))
        );
}

public sealed record CombatMovementRange(
    int Id,
    int Column,
    int Row,
    double Diameter,
    string Colour,
    bool IsVisible
);

public static class CombatActionChoices
{
    public static readonly string[] Minor =
    [
        "Aim",
        "Change Stance",
        "Draw/Holster",
        "Reload (fast)",
        "Move",
        "Other",
        "Tag Target",
    ];
    public static readonly string[] Major =
    [
        "Melee Attack",
        "Ranged Attack",
        "Leadership",
        "Reload (slow)",
        "Skill Check",
    ];

    public static bool UnavailableWhileHiding(string action) =>
        action is "Melee Attack" or "Ranged Attack" or "Aim" or "Tag Target";

    public static readonly string[] Stances = ["Standing", "Crouching", "Prone"];

    /// <summary>The three rows of the panel, in turn order.</summary>
    public static readonly string[] RowTitles = ["Minor Before", "Major Action", "Minor After"];

    /// <summary>What a row shows when nothing is chosen in it.</summary>
    public static string EmptyLabel(int row) => row == 2 ? "Do nothing" : "None";

    /// <summary>The circle colour when the token is farther from where its turn started than
    /// its selected Moves reach.</summary>
    public const string OutOfRangeColour = "#ffa500";
}

public sealed partial class Encounter
{
    private readonly Dictionary<int, CombatantActionState> actions = [];

    private static CombatantActionState NormalizeActions(CombatantActionState state)
    {
        if (state.BeforeMajorActions is null)
        {
            if (state.MinorActions is null)
            {
                if (state.Action == "Aim")
                    state = state with { MinorActions = [], AimSelections = 1 };
                else if (state.Action == "Move")
                    state = state with
                    {
                        MinorActions = [],
                        MoveSelections = state.MovementDiameter switch
                        {
                            13.5 => 1,
                            25.5 => 2,
                            _ => 3,
                        },
                        MovementDiameter = state.MovementDiameter ?? 37.5,
                    };
                else if (CombatActionChoices.Minor.Contains(state.Action))
                    state = state with { MinorActions = [state.Action!] };
                else if (CombatActionChoices.Major.Contains(state.Action))
                    state = state with { MinorActions = [], MajorAction = state.Action };
                else
                    state = state with
                    {
                        MinorActions = [],
                        Action = null,
                        MovementDiameter = null,
                        RangeColumn = null,
                        RangeRow = null,
                    };
            }
            state = state with
            {
                BeforeMajorActions = state.ColumnActions(1).ToArray(),
                AfterMajorActions = state.AfterMajorActions ?? [],
            };
        }
        // Each row holds one action. Older saves could stack several minor actions in a column:
        // with a major action the first is kept, and without one they fill the rows in order.
        var before = state.BeforeMajorActions ?? [];
        var after = state.AfterMajorActions ?? [];
        if (state.MajorAction is not null)
        {
            if (before.Count + after.Count > 1 || state.MiddleMinorAction is not null)
            {
                state = state.WithRows(
                    before.FirstOrDefault(),
                    state.MajorAction,
                    before.Count == 0 ? after.FirstOrDefault() : null
                );
                if (!state.NeedsStance)
                    state = state with { PendingStance = null };
            }
        }
        else if (before.Count > 1 || after.Count > 1)
        {
            var sequence = state.ColumnActions(1).Concat(after).Take(3).ToArray();
            state = state.WithRows(
                sequence.ElementAtOrDefault(0),
                sequence.ElementAtOrDefault(1),
                sequence.ElementAtOrDefault(2)
            );
        }
        if (
            state.AutomaticMoveRows is { Count: > 0 } automatic
            && automatic.Any(row => state.RowAction(row) != "Move")
        )
        {
            var kept = automatic.Where(row => state.RowAction(row) == "Move").ToArray();
            state = state with { AutomaticMoveRows = kept, AutomaticMove = kept.Length > 0 };
        }
        return state with { MovementDiameter = MovementDiameterFor(state) };
    }

    private static double? MovementDiameterFor(CombatantActionState state)
    {
        if (state.ActionsResolved)
            return null;
        var moves = state.MoveCount;
        var distance = state.SelectedStance switch
        {
            "Crouching" => (double)state.Speed,
            "Prone" => state.Speed / 2.0,
            _ => state.Speed * 2.0,
        };
        // Each Move made with a speed burst covers double Speed.
        return moves == 0 ? null : 1.5 + distance * (moves + state.PendingSpeedBursts);
    }

    public void ResetActions(int id, IReadOnlyList<SceneCombatant> entries)
    {
        RequireActor(id, entries);
        var state = ReleaseTargetReaction(ActionFor(id));
        actions[id] = new CombatantActionState(
            TargetId: state.TargetId,
            AutoAttack: state.AutoAttack,
            AutoScore: state.AutoScore,
            ExtraTargets: state
                .ExtraTargets?.Select(t => new AutoAttackTarget(t.TargetId))
                .ToArray(),
            TargetTagged: state.TargetTagged,
            Stance: state.Stance,
            CarriedAimBonus: state.ResolvedAimBonus ?? state.CarriedAimBonus,
            TurnOriginColumn: state.TurnOriginColumn,
            TurnOriginRow: state.TurnOriginRow,
            ReactionCount: state.ReactionCount,
            BehindCover: state.BehindCover,
            Hiding: state.Hiding,
            Elevated: state.Elevated,
            Flying: state.Flying,
            NaturalAttackId: state.NaturalAttackId,
            Unconscious: state.Unconscious,
            Speed: state.Speed,
            SpeedBurst: state.SpeedBurst,
            SpeedBurstLimit: state.SpeedBurstLimit,
            SpeedBurstsUsed: state.SpeedBurstsUsed,
            CoverProtection: state.CoverProtection,
            TargetHasBeenHit: state.TargetHasBeenHit
        );
    }

    public CombatantActionState ActionFor(int id) =>
        NormalizeActions(actions.GetValueOrDefault(id) ?? new());

    private SceneCombatant RequireActor(int id, IReadOnlyList<SceneCombatant> entries)
    {
        var actor =
            entries.FirstOrDefault(e => e.Id == id)
            ?? throw new ArgumentException("Select a combatant in this scene.");
        if (!Active || IsDead(actor))
            throw new ArgumentException("Choose a living combatant during an encounter.");
        actions[id] = WithSpeed(ActionFor(id), actor);
        return actor;
    }

    /// <summary>Whether an action can be chosen at all this turn, whatever the row.</summary>
    public bool CanChooseAction(int id, string action, bool smartTracker = false)
    {
        var state = ActionFor(id);
        if (state.ActionsResolved)
            return false;
        if (action == "Aim" && state.AutomaticFire)
            return false;
        if (action == "Tag Target" && (!smartTracker || !state.TargetHasBeenHit))
            return false;
        if (state.SelectedHiding && CombatActionChoices.UnavailableWhileHiding(action))
            return false;
        return CombatActionChoices.Major.Contains(action)
            || CombatActionChoices.Minor.Contains(action);
    }

    /// <summary>Puts an action in a row. A major action always goes in row 2, the Major Action
    /// row; a minor action goes in the row given, which may be row 2 when no major action is
    /// taken. Each row holds one action, so this replaces what was there.</summary>
    public void ChooseAction(
        int id,
        string action,
        IReadOnlyList<SceneCombatant> entries,
        int column = 1,
        bool smartTracker = false
    )
    {
        var actor = RequireActor(id, entries);
        RequireUnresolved(id);
        EnsureTurnOrigin(id, entries);
        if (!CombatActionChoices.Minor.Concat(CombatActionChoices.Major).Contains(action))
            throw new ArgumentException("Choose an available action.");
        if (action == "Tag Target" && (!smartTracker || !ActionFor(id).TargetHasBeenHit))
            throw new ArgumentException(
                "Tag Target requires Smart Tracker and a target that has been hit."
            );
        if (ActionFor(id).SelectedHiding && CombatActionChoices.UnavailableWhileHiding(action))
            throw new ArgumentException(
                "Stop Hiding before attacking, aiming or tagging a target."
            );
        if (!CanChooseAction(id, action, smartTracker))
            throw new ArgumentException("That action is not available this turn.");
        var row = CombatActionChoices.Major.Contains(action) ? 2 : column;
        actions[id] = ActionsChanged(PlaceAction(ActionFor(id), row, action), actor, action);
    }

    /// <summary>Sets a row back to None (or Do nothing).</summary>
    public void ClearAction(int id, int row, IReadOnlyList<SceneCombatant> entries)
    {
        var actor = RequireActor(id, entries);
        RequireUnresolved(id);
        var state = ActionFor(id);
        if (row is not (1 or 2 or 3))
            throw new ArgumentException("Choose a row from 1 to 3.");
        // Clearing is allowed in a closed row too; a closed row is already empty.
        actions[id] = ActionsChanged(PlaceAction(state, row, null), actor, null);
    }

    /// <summary>The Aim quick selector: every open row with nothing chosen becomes Aim, so a
    /// Move followed by the button gives Move, Aim, Aim.</summary>
    public void AimUnsetActions(int id, IReadOnlyList<SceneCombatant> entries)
    {
        var actor = RequireActor(id, entries);
        RequireUnresolved(id);
        EnsureTurnOrigin(id, entries);
        if (!CanChooseAction(id, "Aim"))
            throw new ArgumentException("Aim is not available this turn.");
        var state = ActionFor(id);
        foreach (var row in new[] { 1, 2, 3 })
            if (state.RowAction(row) is null && state.RowEnabled(row))
                state = PlaceAction(state, row, "Aim");
        actions[id] = ActionsChanged(state, actor, "Aim");
    }

    private static CombatantActionState PlaceAction(
        CombatantActionState state,
        int row,
        string? action
    )
    {
        if (row is not (1 or 2 or 3))
            throw new ArgumentException("Choose a row from 1 to 3.");
        if (action is not null && !state.RowEnabled(row))
            throw new ArgumentException("Only one Minor Action can be taken with a Major Action.");
        var rows = new[] { state.RowAction(1), state.RowAction(2), state.RowAction(3) };
        rows[row - 1] = action;
        // A major action leaves room for one minor action: Minor Before is the one kept.
        if (CombatActionChoices.Major.Contains(rows[1]) && rows[0] is not null)
            rows[2] = null;
        var automatic = (state.AutomaticMoveRows ?? [])
            .Where(r => r != row && rows[r - 1] == "Move")
            .ToArray();
        return state.WithRows(rows[0], rows[1], rows[2]) with
        {
            AutomaticMoveRows = automatic,
            AutomaticMove = automatic.Length > 0,
        };
    }

    // Brings everything that follows from the chosen actions back in step with them.
    private CombatantActionState ActionsChanged(
        CombatantActionState state,
        SceneCombatant actor,
        string? action
    )
    {
        if (state.MajorAction != "Ranged Attack")
            state = state with
            {
                AutoAttack = "Single",
                AutoScore = 0,
                ExtraTargets = [],
                AutoAttackResults = null,
            };
        var moves = state.MoveCount;
        state = state with
        {
            MovementDiameter = MovementDiameterFor(state),
            RangeColumn =
                moves == 0 ? null : state.TurnOriginColumn ?? state.RangeColumn ?? actor.Column,
            RangeRow = moves == 0 ? null : state.TurnOriginRow ?? state.RangeRow ?? actor.Row,
            Action = action,
        };
        if (!state.NeedsReaction)
            state = ReleaseTargetReaction(state);
        if (!state.NeedsStance)
            state = state with
            {
                PendingStance = null,
                MovementDiameter = MovementDiameterFor(state with { PendingStance = null }),
            };
        return state;
    }

    public void SetTarget(int id, int? targetId, IReadOnlyList<SceneCombatant> entries)
    {
        var actor = RequireActor(id, entries);
        RequireUnresolved(id);
        EnsureTurnOrigin(id, entries);
        if (targetId is int target && !entries.Any(e => e.Id == target && e.Id != actor.Id))
            throw new ArgumentException("Choose another combatant, or clear the target.");
        var state = ActionFor(id);
        if (state.TargetId != targetId)
            state = ReleaseTargetReaction(state);
        actions[id] = state with
        {
            TargetId = targetId,
            TargetTagged = state.TargetId == targetId && state.TargetTagged,
            TargetHasBeenHit = state.TargetId == targetId && state.TargetHasBeenHit,
        };
    }

    public void SetStance(int id, string stance, IReadOnlyList<SceneCombatant> entries)
    {
        RequireActor(id, entries);
        RequireUnresolved(id);
        if (!CombatActionChoices.Stances.Contains(stance))
            throw new ArgumentException("Choose Standing, Crouching or Prone.");
        var state = ActionFor(id) with { PendingStance = stance };
        actions[id] = state with { MovementDiameter = MovementDiameterFor(state) };
    }

    public bool EnsureTurnOrigin(int id, IReadOnlyList<SceneCombatant> entries, bool reset = false)
    {
        if (!Active || entries.FirstOrDefault(e => e.Id == id) is not { OnMap: true } actor)
            return false;
        var state = WithSpeed(ActionFor(id), actor);
        actions[id] = state;
        if (!reset && state.TurnOriginColumn.HasValue && state.TurnOriginRow.HasValue)
            return false;
        actions[id] = state with
        {
            TurnOriginColumn = reset ? actor.Column : state.RangeColumn ?? actor.Column,
            TurnOriginRow = reset ? actor.Row : state.RangeRow ?? actor.Row,
        };
        return true;
    }

    public void SelectCombatant(int id, IReadOnlyList<SceneCombatant> entries)
    {
        if (!entries.Any(e => e.Id == id))
            throw new ArgumentException("Choose a combatant in this scene.");
        if (SelectedId == id)
            return;
        SelectedId = id;
        EnsureTurnOrigin(id, entries, true);
    }

    private void CaptureSelectedOrigin(IReadOnlyList<SceneCombatant> entries, bool reset = false)
    {
        if (SelectedId is int id)
            EnsureTurnOrigin(id, entries, reset);
    }

    public bool AnchorMovement(int id, int column, int row)
    {
        if (!Active)
            return false;
        var state = ActionFor(id);
        var updated = state with
        {
            TurnOriginColumn = state.TurnOriginColumn ?? column,
            TurnOriginRow = state.TurnOriginRow ?? row,
        };
        if (
            updated.MovementDiameter.HasValue
            && !updated.RangeColumn.HasValue
            && !updated.RangeRow.HasValue
        )
            updated = updated with
            {
                RangeColumn = updated.TurnOriginColumn,
                RangeRow = updated.TurnOriginRow,
            };
        if (updated == state)
            return false;
        actions[id] = updated;
        return true;
    }

    private static CombatantActionState EndTurn(CombatantActionState state, bool carryAim) =>
        state with
        {
            Action = null,
            MinorActions = [],
            BeforeMajorActions = [],
            AfterMajorActions = [],
            MajorAction = null,
            MiddleMinorAction = null,
            AutomaticMoveRows = null,
            AimSelections = 0,
            MoveSelections = 0,
            CarriedAimBonus = carryAim ? state.ResolvedAimBonus ?? state.CarriedAimBonus : 0,
            MovementDiameter = null,
            RangeColumn = null,
            RangeRow = null,
            TurnOriginColumn = null,
            TurnOriginRow = null,
            TargetReaction = "None",
            TargetReactionCover = null,
            ReactionColumn = null,
            ReactionRow = null,
            PendingStance = null,
            TargetReactionStance = null,
            ActionsResolved = false,
            ResolvedAimBonus = null,
            PendingBehindCover = null,
            PendingHiding = null,
            PendingElevated = null,
            PendingFlying = null,
            PendingCoverProtection = null,
            HasPendingCoverProtection = false,
            ResolvedAttackModifiers = null,
            AttackOutcome = null,
            AutoAttack = "Single",
            AutoScore = 0,
            ExtraTargets = [],
            AutoAttackResults = null,
            PreviewTargetIndex = 0,
            AutomaticMove = false,
            SpeedBurst = false,
            // Unresolved Moves made with a speed burst still use it up when the turn ends.
            SpeedBurstsUsed = state.SpeedBurstsUsed + state.PendingSpeedBursts,
        };

    private void ClearMovement(int? id)
    {
        if (id is int actor && actions.ContainsKey(actor))
            actions[actor] = EndTurn(ActionFor(actor), true);
    }

    private void ResetTurnActions()
    {
        foreach (var id in actions.Keys)
            actions[id] = EndTurn(ActionFor(id), false) with
            {
                ReactionCount = 0,
                SpeedBurstsUsed = 0,
            };
    }

    public IReadOnlyList<CombatMovementRange> MovementRanges(IReadOnlyList<SceneCombatant> entries)
    {
        foreach (var entry in entries)
            if (
                actions.TryGetValue(entry.Id, out var state)
                && (
                    state.Speed != SpeedFor(entry)
                    || state.SpeedBurstLimit != SpeedBurstLimitFor(entry)
                )
            )
                actions[entry.Id] = NormalizeActions(WithSpeed(state, entry));
        return !Active
            ? []
            : entries
                .Where(e =>
                    e.OnMap
                    && ActionFor(e.Id).MovementDiameter.HasValue
                    && ActionFor(e.Id).RangeColumn.HasValue
                    && ActionFor(e.Id).RangeRow.HasValue
                )
                .Select(e =>
                {
                    var state = ActionFor(e.Id);
                    // The circle turns orange when the token stands farther from where the turn
                    // started than the selected Moves reach, with the same 0.8 m to spare that
                    // drag-to-move allows. Nothing stops the token being there.
                    var distance =
                        Math.Sqrt(
                            Math.Pow(e.Column!.Value - state.RangeColumn!.Value, 2)
                                + Math.Pow(e.Row!.Value - state.RangeRow!.Value, 2)
                        ) * 1.5;
                    var reach = (state.MovementDiameter!.Value - 1.5) / 2;
                    return new CombatMovementRange(
                        e.Id,
                        state.RangeColumn!.Value,
                        state.RangeRow!.Value,
                        state.MovementDiameter!.Value,
                        distance - .8 > reach + 1e-9
                            ? CombatActionChoices.OutOfRangeColour
                            : state.RangeColour,
                        e.IsVisible
                    );
                })
                .Concat(TargetReactionRanges(entries))
                .ToArray();
    }
}
