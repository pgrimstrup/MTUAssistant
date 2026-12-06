namespace MTU.Core;

public sealed record AutomaticMoveContext(
    int Id,
    int Round,
    int Column,
    int Row,
    double Speed,
    // Moves the GM chose by hand: dragging never takes these away.
    int FixedMoves,
    string Colour,
    bool IsVisible,
    int BurstMoves = 0,
    // The most Moves the turn can hold: the fixed ones plus every row dragging may fill.
    int MaxMoves = 3
);

public sealed partial class Encounter
{
    public AutomaticMoveContext? AutomaticMoveFor(IReadOnlyList<SceneCombatant> entries)
    {
        if (
            !Active
            || entries.FirstOrDefault(e => e.Id == SelectedId) is not { OnMap: true } actor
            || IsDead(actor)
        )
            return null;
        var state = ActionFor(actor.Id);
        if (state.ActionsResolved)
            return null;
        var speed =
            SpeedFor(actor)
            * (
                state.SelectedStance == "Prone" ? .25
                : state.SelectedStance == "Crouching" ? .5
                : 1
            );
        if (
            speed <= 0
            || state.TurnOriginColumn is not int column
            || state.TurnOriginRow is not int row
        )
            return null;
        var chosen = WithoutAutomaticMoves(state);
        return new(
            actor.Id,
            Round,
            column,
            row,
            speed,
            chosen.MoveCount,
            state.RangeColour,
            actor.IsVisible,
            state.SpeedBurst ? state.SpeedBurstsRemaining : 0,
            chosen.MoveCount + FreeMoveRows(chosen).Count
        );
    }

    // The state with the Moves that dragging added taken out again.
    private static CombatantActionState WithoutAutomaticMoves(CombatantActionState state)
    {
        var automatic = state.AutomaticMoveRows ?? [];
        string? Keep(int row) => automatic.Contains(row) ? null : state.RowAction(row);
        return automatic.Count == 0
            ? state
            : state.WithRows(Keep(1), Keep(2), Keep(3)) with
            {
                AutomaticMoveRows = [],
                AutomaticMove = false,
            };
    }

    // The rows dragging may set to Move, in turn order: every open row with nothing chosen.
    // With a major action that is one minor row at most, and Minor Before is the one used.
    private static IReadOnlyList<int> FreeMoveRows(CombatantActionState state) =>
        state.MajorAction is not null
            ? state.RowAction(1) is null && state.RowAction(3) is null
                ? [1]
                : []
            : new[] { 1, 2, 3 }.Where(row => state.RowAction(row) is null).ToArray();

    public bool SetAutomaticMovement(
        int id,
        int column,
        int row,
        int round,
        int originColumn,
        int originRow,
        IReadOnlyList<SceneCombatant> entries
    )
    {
        var context = AutomaticMoveFor(entries);
        if (
            context is null
            || context.Id != id
            || context.Round != round
            || context.Column != originColumn
            || context.Row != originRow
            || column < 0
            || row < 0
        )
            return false;
        var distance =
            Math.Sqrt(Math.Pow(column - originColumn, 2) + Math.Pow(row - originRow, 2)) * 1.5;
        var actor = entries.First(e => e.Id == id);
        var chosen = WithoutAutomaticMoves(WithSpeed(ActionFor(id), actor));
        // Moves chosen by hand count towards the distance; the rest go in the free rows. When
        // there are too few rows the token is simply out of range (see MovementRanges).
        var added = FreeMoveRows(chosen)
            .Take(
                Math.Max(
                    0,
                    AutomaticMoveCount(distance, context.Speed, context.BurstMoves)
                        - chosen.MoveCount
                )
            )
            .ToArray();
        string? Row(int row) => added.Contains(row) ? "Move" : chosen.RowAction(row);
        var state = chosen.WithRows(Row(1), Row(2), Row(3)) with
        {
            AutomaticMove = added.Length > 0,
            AutomaticMoveRows = added,
        };
        actions[id] = ActionsChanged(state, actor, added.Length > 0 ? "Move" : state.Action);
        return true;
    }

    public void CancelAutomaticMovement(int id, CombatantActionState previous)
    {
        var current = ActionFor(id);
        if (
            (current.AutomaticMove || previous.AutomaticMove)
            && current.TurnOriginColumn == previous.TurnOriginColumn
            && current.TurnOriginRow == previous.TurnOriginRow
        )
            actions[id] = previous;
    }
}
