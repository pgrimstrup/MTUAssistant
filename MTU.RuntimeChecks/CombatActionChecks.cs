using System.Text.Json;
using MTU.Core;

public static class CombatActionChecks
{
    public static void Run()
    {
        AttackModifierChecks.Run();
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        var rifle = new CharacterEquipmentDetails
        {
            Equipped = true,
            Equipment = new EquipmentItem
            {
                Kind = EquipmentKind.Weapon,
                Name = "Rifle",
                Range = 100,
                Damage = "3D",
                Traits = "Scope",
            },
        };
        var loadout = new CombatLoadout([
            rifle,
            new()
            {
                Equipped = true,
                Equipment = new()
                {
                    Kind = EquipmentKind.Armour,
                    Name = "Suit",
                    Protection = 12,
                },
            },
            new()
            {
                Equipped = true,
                Equipment = new()
                {
                    Kind = EquipmentKind.Armour,
                    Name = "Helmet",
                    Protection = 2,
                },
            },
            new()
            {
                Equipment = new() { Kind = EquipmentKind.Weapon, Name = "Unequipped" },
            },
        ]);
        Check(
            loadout.Armour == "Suit (DR +12), Helmet (DR +2)"
                && loadout.Weapons == "Rifle (100m, 3D)",
            "Equipped gear summary"
        );
        var profile = new CombatWeaponRange(20, true, 1);
        foreach (
            var (distance, band) in new[]
            {
                (4.9, "Short Range"),
                (5d, "Medium Range"),
                (20d, "Long Range"),
                (40d, "Extreme Range"),
                (80d, "Out of Range"),
            }
        )
            Check(profile.Band(distance) == band, "Strict range boundary " + distance);
        Check(
            new CombatWeaponRange(1000, false, 6).Band(101) == "Extreme Range",
            "Aim needs a scope beyond 100m"
        );
        Check(
            new CombatWeaponRange(1000, true, 0).Band(101) == "Extreme Range",
            "Scope needs Aim beyond 100m"
        );
        Check(
            new CombatWeaponRange(1000, true, 1).Band(101) == "Short Range",
            "Scoped Aim restores normal bands"
        );
        Check(
            new CombatWeaponRange(1000, false, 0).Band(100) == "Short Range",
            "100m itself uses normal bands"
        );
        Check(
            loadout
                .RangeFor(
                    new CombatantActionState(
                        CarriedAimBonus: 3,
                        MajorAction: "Ranged Attack",
                        AfterMajorActions: ["Aim"]
                    )
                )
                ?.AimBonus == 3,
            "Scope uses Aim at shot, before it is consumed"
        );
        rifle.Equipment.Traits = "";
        rifle.Scope = true;
        Check(
            loadout.RangeFor(new CombatantActionState(CarriedAimBonus: 1))?.Scope == true,
            "Scope attachment supported"
        );
        var hero = new SceneCombatant(
            1,
            1,
            "Hero",
            false,
            false,
            true,
            2,
            3,
            "777777",
            null,
            "Player"
        );
        var enemy = new SceneCombatant(
            2,
            2,
            "Guard",
            true,
            false,
            false,
            7,
            8,
            "777777",
            null,
            "",
            "Mercenary"
        );
        var roster = new[] { hero, enemy };
        Encounter Fresh()
        {
            var e = new Encounter();
            e.Begin(roster, true, true, 0, new Dictionary<int, int> { { 1, 20 } }, () => 7);
            return e;
        }
        var aimShoot = Fresh();
        aimShoot.SetTarget(1, 2, roster);
        aimShoot.ChooseAction(1, "Aim", roster, 1);
        aimShoot.ChooseAction(1, "Ranged Attack", roster, 2);
        Check(
            aimShoot.ActionFor(1).SequenceSummary == "Aim → Ranged Attack"
                && aimShoot.ActionFor(1).RangedAimBonus == 1,
            "Aim before shooting contributes to the shot"
        );
        var shootAim = Fresh();
        shootAim.ChooseAction(1, "Aim", roster, 3);
        shootAim.ChooseAction(1, "Ranged Attack", roster, 2);
        Check(
            shootAim.ActionFor(1).SequenceSummary == "Ranged Attack → Aim"
                && shootAim.ActionFor(1).RangedAimBonus == 0
                && shootAim.ActionFor(1).AimBonus == 1,
            "Shoot-Aim has no new Aim bonus on this shot, regardless of click order"
        );
        Check(aimShoot.ActionFor(1).AimBonus == 0, "Ranged Attack consumes its Aim bonus");
        var aimAimMove = Fresh();
        aimAimMove.ChooseAction(1, "Aim", roster, 1);
        aimAimMove.ChooseAction(1, "Aim", roster, 2);
        aimAimMove.ChooseAction(1, "Move", roster, 3);
        Check(
            aimAimMove.ActionFor(1).SequenceSummary == "Aim → Aim → Move"
                && aimAimMove.ActionFor(1).AimBonus == 0,
            "Aim-Aim-Move clears the Aim bonus"
        );
        var carriedShot = Fresh();
        for (var row = 1; row <= 3; row++)
            carriedShot.ChooseAction(1, "Aim", roster, row);
        carriedShot.ResolveActions(1, roster);
        carriedShot.Next(roster);
        carriedShot.Next(roster);
        carriedShot.ChooseAction(1, "Ranged Attack", roster, 2);
        carriedShot.ChooseAction(1, "Aim", roster, 3);
        Check(
            carriedShot.ActionFor(1).RangedAimBonus == 3 && carriedShot.ActionFor(1).AimBonus == 1,
            "Shoot uses carried +3, resets it, then Aim creates +1"
        );
        var resumedShot = new Encounter();
        resumedShot.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(carriedShot.Snapshot())
            )!,
            roster
        );
        Check(
            resumedShot.ActionFor(1).RangedAimBonus == 3 && resumedShot.ActionFor(1).AimBonus == 1,
            "Aim consumption survives reload"
        );
        resumedShot.SetTarget(1, 2, roster);
        resumedShot.ResolveActions(1, roster);
        resumedShot.Next(roster);
        resumedShot.Next(roster);
        Check(
            resumedShot.ActionFor(1).AimBonus == 1,
            "Only post-shot Aim carries into the next turn"
        );
        var reloadAim = Fresh();
        reloadAim.ChooseAction(1, "Reload (fast)", roster, 1);
        reloadAim.ChooseAction(1, "Aim", roster, 2);
        reloadAim.ChooseAction(1, "Aim", roster, 3);
        Check(
            reloadAim.ActionFor(1).MinorCount == 3
                && reloadAim.ActionFor(1).SequenceSummary == "Reload (fast) → Aim → Aim"
                && reloadAim.ActionFor(1).AimBonus == 2,
            "Reload-Aim-Aim preserves explicit order and a shared minor total"
        );
        var moveReloadAim = Fresh();
        moveReloadAim.ChooseAction(1, "Move", roster, 1);
        moveReloadAim.ChooseAction(1, "Reload (fast)", roster, 2);
        moveReloadAim.ChooseAction(1, "Aim", roster, 3);
        Check(
            moveReloadAim.ActionFor(1).SequenceSummary == "Move → Reload (fast) → Aim"
                && moveReloadAim.ActionFor(1).AimBonus == 1,
            "Move-Reload-Aim is explicit"
        );
        var e = Fresh();
        e.ChooseAction(1, "Aim", roster, 1);
        e.ChooseAction(1, "Reload (fast)", roster, 3);
        Check(
            e.ActionFor(1).AimBonus == 0 && e.ActionFor(1).AimSelections == 1,
            "A later non-ranged action clears the bonus without erasing its earlier Aim selection"
        );
        e = Fresh();
        e.ChooseAction(1, "Reload (fast)", roster, 1);
        e.ChooseAction(1, "Reload (fast)", roster, 3);
        Check(
            e.ActionFor(1).MinorCount == 2
                && e.ActionFor(1).ColumnActions(1).Count == 1
                && e.ActionFor(1).ColumnActions(3).Count == 1,
            "The two minor rows have independent selections"
        );
        Check(
            CombatActionChoices.Major.All(a => e.CanChooseAction(1, a)),
            "A major action can still be chosen over two minor actions"
        );
        e.ChooseAction(1, "Leadership", roster, 2);
        e.ChooseAction(1, "Skill Check", roster, 2);
        Check(
            e.ActionFor(1).MajorAction == "Skill Check"
                && e.ActionFor(1).RowAction(1) == "Reload (fast)"
                && e.ActionFor(1).RowAction(3) is null,
            "Major selections remain exclusive and keep Minor Before"
        );
        e.ClearAction(1, 1, roster);
        e.ChooseAction(1, "Aim", roster, 3);
        Check(
            e.ActionFor(1).MajorAction == "Skill Check"
                && e.ActionFor(1).MinorCount == 1
                && e.ActionFor(1).ColumnActions(1).Count == 0,
            "The one minor action can move to Minor After once Minor Before is None"
        );
        e = Fresh();
        for (var i = 1; i <= 3; i++)
        {
            e.ChooseAction(1, "Aim", roster, i);
            Check(
                e.ActionFor(1).AimSelections == i && e.ActionFor(1).AimBonus == i,
                "Each row of Aim adds one"
            );
        }
        e.ResolveActions(1, roster);
        e.Next(roster);
        e.Next(roster);
        Check(
            e.ActionFor(1).MinorCount == 0 && e.ActionFor(1).AimBonus == 3,
            "Aim carries while every row resets"
        );
        for (var i = 1; i <= 3; i++)
            e.ChooseAction(1, "Aim", roster, i);
        Check(e.ActionFor(1).AimBonus == 6, "Aim remains capped at six");
        for (var i = 1; i <= 3; i++)
            e.ClearAction(1, i, roster);
        Check(e.ActionFor(1).AimBonus == 3, "Clearing the rows retains carried Aim");
        e = Fresh();
        foreach (var count in new[] { 1, 2, 3 })
        {
            e.ChooseAction(1, "Move", roster, count);
            Check(
                e.ActionFor(1).MoveSelections == count
                    && e.MovementRanges(roster).Single().Diameter == 1.5 + 12 * count,
                "Each row of Move adds a Move to the circle"
            );
        }
        foreach (var row in new[] { 1, 2, 3 })
            e.ClearAction(1, row, roster);
        Check(e.MovementRanges(roster).Count == 0, "Clearing every Move clears the circle");
        var restored = new Encounter();
        restored.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(moveReloadAim.Snapshot())
            )!,
            roster
        );
        Check(
            restored.ActionFor(1).SequenceSummary == moveReloadAim.ActionFor(1).SequenceSummary
                && restored.ActionFor(1).AimBonus == 1,
            "Ordered selections survive reload"
        );
        restored.ResolveActions(1, roster);
        restored.Next(roster);
        Check(
            restored.MovementRanges(roster).Count == 0
                && restored.ActionFor(1).MinorCount == 0
                && restored.ActionFor(1).AimBonus == 1,
            "Turn end clears ordered selections and ranges while carrying final Aim"
        );
        var generic = hero with { Tactics = 2 };
        Check(
            Encounter.TravellerTacticsLevel(generic) == 0
                && Encounter.TravellerTacticsLevel(hero) is null,
            "Generic Tactics qualifies and missing skill remains untrained"
        );
        Check(
            Encounter.RollTravellers(new[] { generic, enemy }, true, () => 7).Tactics == -1,
            "Auto-initiative rolls generic Tactics as well as Military Tactics"
        );
        Check(
            Encounter.RollTravellers(new[] { generic }, false, () => 7).Tactics == 0,
            "Unaware Travellers do not use Tactics"
        );
        // Initiative is the Effect of a DEX or INT check for Travellers and NPCs alike.
        var quick = new SceneCombatant(41, 41, "Quick", false, false, true, 0, 0, "7A7777");
        var bright = new SceneCombatant(42, 42, "Bright", false, false, true, 1, 0, "777C77");
        var guard = new SceneCombatant(43, 43, "Guard", true, false, true, 2, 0, "7A7777");
        var initiativeRoster = new[] { quick, bright, guard };
        var rolled = Encounter.RollTravellers(initiativeRoster, false, () => 7);
        Check(
            rolled.Initiative.Count == 2
                && rolled.Initiative[41] == 0
                && rolled.Initiative[42] == 1
                && Encounter.InitiativeEffect(quick, 2) == -5
                && Encounter.InitiativeEffect(quick, 12) == 5,
            "Auto-rolled Traveller initiative is the Effect: 2D + the better of DEX and INT DM - 8"
        );
        var effectEncounter = new Encounter();
        effectEncounter.Begin(initiativeRoster, true, true, 0, rolled.Initiative, () => 7);
        Check(
            effectEncounter.Initiative[43] == 0
                && effectEncounter.Initiative[41] == 0
                && effectEncounter.Initiative[42] == 1,
            "NPC initiative is rolled as an Effect, on the same scale as the Travellers' numbers"
        );
        Check(
            effectEncounter
                .Order(initiativeRoster)
                .Select(c => c.Id)
                .SequenceEqual(new[] { 42, 41, 43 }),
            "Equal initiative Effects fall back to DEX, INT, then Travellers first"
        );
        Check(
            effectEncounter.Snapshot().InitiativeIsEffect
                && JsonSerializer
                    .Serialize(effectEncounter.Snapshot())
                    .Contains("\"InitiativeIsEffect\":true"),
            "Saved encounters record that their initiative is an Effect"
        );
        // An encounter saved before the change holds 2D + DM for everyone and has no marker.
        var rawSnapshot = JsonSerializer.Deserialize<EncounterSnapshot>(
            """{"Active":true,"Round":1,"SelectedId":42,"EnemyTactics":0,"Initiative":{"41":8,"42":9,"43":8},"Ambush":{}}"""
        )!;
        var converted = new Encounter();
        converted.Restore(rawSnapshot, initiativeRoster);
        Check(
            !rawSnapshot.InitiativeIsEffect
                && rawSnapshot.EnemyAware
                && converted.Initiative[41] == 0
                && converted.Initiative[42] == 1
                && converted.Initiative[43] == 0
                && converted.SelectedId == 42
                && converted.Snapshot().InitiativeIsEffect,
            "An encounter saved with raw 2D + DM initiative becomes Effects when restored, keeping its order"
        );
        var lateGuard = guard with { Id = 44, CharacterId = 44, Name = "Late Guard" };
        var grownRoster = initiativeRoster.Append(lateGuard).ToArray();
        converted.AddCombatant(lateGuard, grownRoster, () => 7);
        Check(
            converted.Initiative[44] == converted.Initiative[43],
            "A combatant joining a converted encounter rolls on the same scale"
        );
        var reloadedInitiative = new Encounter();
        reloadedInitiative.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(converted.Snapshot())
            )!,
            grownRoster
        );
        Check(
            reloadedInitiative
                .Initiative.OrderBy(p => p.Key)
                .SequenceEqual(converted.Initiative.OrderBy(p => p.Key)),
            "Converted initiative is not converted a second time"
        );
        e = Fresh();
        e.ChooseAction(1, "Draw/Holster", roster, 1);
        e.ChooseAction(1, "Other", roster, 2);
        e.ChooseAction(1, "Move", roster, 3);
        Check(
            e.ActionFor(1).MinorCount == 3
                && CombatActionChoices
                    .Minor.Where(a => a != "Tag Target")
                    .All(a => e.CanChooseAction(1, a)),
            "Three minor actions fill the three rows, and any of them can still be changed"
        );
        var originCheck = Fresh();
        var movedRoster = new[] { hero with { Column = 8, Row = 9 }, enemy };
        originCheck.ChooseAction(1, "Move", movedRoster, 1);
        Check(
            originCheck.MovementRanges(movedRoster).Single() is { Column: 2, Row: 3 },
            "Selecting Move after moving still uses the turn-start cell"
        );
        originCheck.ClearAction(1, 1, movedRoster);
        originCheck.ChooseAction(1, "Move", movedRoster, 3);
        Check(
            originCheck.MovementRanges(movedRoster).Single() is { Column: 2, Row: 3 },
            "Taking Move off and choosing it again never shifts the turn origin"
        );
        var restoredOrigin = new Encounter();
        restoredOrigin.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(originCheck.Snapshot())
            )!,
            movedRoster
        );
        Check(
            restoredOrigin.MovementRanges(movedRoster).Single() is { Column: 2, Row: 3 },
            "Turn origin persists across reload after the token has moved"
        );
        restoredOrigin.Next(movedRoster);
        restoredOrigin.Next(movedRoster);
        restoredOrigin.ChooseAction(1, "Move", movedRoster, 1);
        Check(
            restoredOrigin.MovementRanges(movedRoster).Single() is { Column: 8, Row: 9 },
            "Next turn captures the combatant's new starting cell"
        );
        var sameSelected = Fresh();
        sameSelected.SelectCombatant(1, movedRoster);
        sameSelected.ChooseAction(1, "Move", movedRoster);
        Check(
            sameSelected.MovementRanges(movedRoster).Single().Column == 2,
            "Re-selecting the current actor does not reset their origin"
        );
        var unplacedStart = new Encounter();
        var unplacedRoster = new[] { hero with { Column = null, Row = null }, enemy };
        unplacedStart.Begin(
            unplacedRoster,
            true,
            true,
            0,
            new Dictionary<int, int> { { 1, 20 } },
            () => 7
        );
        Check(
            unplacedStart.AnchorMovement(1, 4, 5),
            "First placement establishes an unplaced combatant's turn origin"
        );
        unplacedStart.ChooseAction(1, "Move", movedRoster);
        Check(
            unplacedStart.MovementRanges(movedRoster).Single() is { Column: 4, Row: 5 },
            "A later move uses the first placement, not its current position"
        );
        var summaryEncounter = new Encounter();
        summaryEncounter.Begin(
            [hero, enemy],
            true,
            true,
            0,
            new Dictionary<int, int> { [hero.Id] = 20 },
            () => 7
        );
        Check(
            CombatActionSummary.Create(summaryEncounter, hero, [hero, enemy], loadout)!.Rows.Last()
                is { Label: "Result", Value: "" },
            "Result is empty before any action is chosen"
        );
        var carriedSummary = new Encounter();
        carriedSummary.Restore(
            summaryEncounter.Snapshot() with
            {
                Actions = new Dictionary<int, CombatantActionState>
                {
                    [hero.Id] = summaryEncounter.ActionFor(hero.Id) with { CarriedAimBonus = 2 },
                },
            },
            [hero, enemy]
        );
        Check(
            CombatActionSummary
                .Create(carriedSummary, hero, [hero, enemy], loadout)!
                .Rows.Last()
                .Value == "Aim +2 carried over",
            "Result names a carried Aim bonus only when there is one"
        );
        summaryEncounter.ChooseAction(hero.Id, "Ranged Attack", [hero, enemy]);
        summaryEncounter.SetTarget(hero.Id, enemy.Id, [hero, enemy]);
        summaryEncounter.SetStance(hero.Id, "Prone", [hero, enemy]);
        var summary = CombatActionSummary.Create(summaryEncounter, hero, [hero, enemy], loadout)!;
        Check(
            summary
                .Rows.Select(r => r.Label)
                .SequenceEqual(
                    new[]
                    {
                        "Combatant",
                        "Armour",
                        "Weapon",
                        "Stance",
                        "Reactions Made",
                        "Target",
                        "Sequence",
                        "Attack Result",
                    }
                ),
            "Summary row order"
        );
        Check(
            summary.Rows.Single(r => r.Label == "Stance").Value == "Prone (-1)",
            "Prone modifier displayed"
        );
        foreach (
            var (band, dm) in new[]
            {
                ("Short Range", "+1"),
                ("Medium Range", "0"),
                ("Long Range", "-2"),
                ("Extreme Range", "-4"),
            }
        )
            Check(
                CombatActionSummary.RangeDescription(band) == $"{band} (DM {dm})",
                "Range DM " + band
            );
        var farEnemy = enemy with { Column = hero.Column + 60, Row = hero.Row };
        var shortWeapon = new CombatLoadout([
            new()
            {
                Equipped = true,
                Equipment = new()
                {
                    Kind = EquipmentKind.Weapon,
                    Name = "Pistol",
                    Range = 10,
                },
            },
        ]);
        var outSummary = CombatActionSummary.Create(
            summaryEncounter,
            hero,
            [hero, farEnemy],
            shortWeapon
        )!;
        Check(
            outSummary
                .Rows.Single(r => r.Label == "Target")
                .Value.Contains("ranged attack cannot be made")
                && outSummary.Rows.Last().Value.Contains("cannot be made"),
            "Out of range blocks ranged attack in summary"
        );
        Check(
            CombatActionSummary.Create(
                summaryEncounter,
                hero with
                {
                    IsVisible = false,
                },
                [hero, enemy],
                loadout,
                true
            )
                is null,
            "Hidden actors have no public action panel"
        );
        var publicEnemy = CombatActionSummary.Create(
            summaryEncounter,
            enemy with
            {
                IsVisible = true,
            },
            [hero, enemy],
            loadout,
            true
        )!;
        Check(
            !publicEnemy.Rows.Any(r => r.Label is "Armour" or "Weapon"),
            "Enemy equipment omitted from public payload"
        );
        var publicTraveller = CombatActionSummary.Create(
            summaryEncounter,
            hero,
            [hero, enemy with { IsVisible = false }],
            loadout,
            true
        )!;
        Check(
            publicTraveller.Rows.Any(r => r.Label == "Armour")
                && publicTraveller.Rows.Single(r => r.Label == "Target").Value == "None",
            "Traveller gear shown and hidden targets omitted"
        );
        var castRoster = new[] { hero, enemy with { IsVisible = true } };
        var castEncounter = Fresh();
        castEncounter.ChooseAction(1, "Aim", castRoster);
        castEncounter.ChooseAction(1, "Ranged Attack", castRoster, 2);
        castEncounter.SetTarget(1, 2, castRoster);
        var gmModifiers = AttackModifierCalculator.Calculate(
            castEncounter,
            hero,
            castRoster,
            loadout
        )!;
        var castSummary = CombatActionSummary.Create(
            castEncounter,
            hero,
            castRoster,
            loadout,
            true
        )!;
        Check(
            castSummary.AttackModifiers is { } castModifiers
                && castModifiers.Rows.SequenceEqual(gmModifiers.Rows)
                && castModifiers.Total == gmModifiers.Total,
            "Cast attack breakdown and total match GM calculation"
        );
        var castJson = JsonSerializer.Serialize(castSummary);
        var castRoundTrip = JsonSerializer.Deserialize<CombatActionSummary>(castJson)!;
        Check(
            castRoundTrip.AttackModifiers!.Total == gmModifiers.Total
                && castRoundTrip.AttackModifiers.Rows.SequenceEqual(gmModifiers.Rows),
            "Cast modifier rows and total survive serialization"
        );
        castEncounter.ResolveActions(1, castRoster, attackModifiers: gmModifiers);
        Check(
            CombatActionSummary
                .Create(castEncounter, hero, castRoster, shortWeapon, true)!
                .AttackModifiers!.Rows.SequenceEqual(gmModifiers.Rows),
            "Resolved Cast modifiers retain the values used for the attack"
        );
        Check(
            CombatActionSummary
                .Create(castEncounter, hero, [hero, enemy], loadout, true)!
                .AttackModifiers
                is null,
            "Hidden target modifiers stay out of Cast payloads"
        );
        castEncounter.ChooseAction(2, "Ranged Attack", castRoster, 2);
        castEncounter.SetTarget(2, 1, castRoster);
        Check(
            CombatActionSummary
                .Create(castEncounter, castRoster[1], castRoster, loadout, true)!
                .AttackModifiers
                is null,
            "NPC attack equipment modifiers stay private"
        );
        castEncounter.ResetActions(1, castRoster);
        Check(
            CombatActionSummary
                .Create(castEncounter, hero, castRoster, loadout, true)!
                .AttackModifiers
                is null,
            "Cast modifier table clears without an attack or Aim"
        );
        castEncounter.ChooseAction(1, "Ranged Attack", castRoster, 2);
        Check(
            CombatActionSummary
                .Create(castEncounter, hero, castRoster, null, true)!
                .AttackModifiers!.UnavailableReason
                is not null,
            "Cast includes unavailable attack calculation reason"
        );
        var movement = Fresh();
        movement.ChooseAction(hero.Id, "Change Stance", roster);
        movement.ChooseAction(hero.Id, "Move", roster, 2);
        Check(
            movement.ActionFor(hero.Id).MovementDiameter == 13.5,
            "Standing movement remains unchanged"
        );
        movement.SetStance(hero.Id, "Crouching", roster);
        Check(
            movement.ActionFor(hero.Id).MovementDiameter == 7.5,
            "Crouching halves movement allowance"
        );
        movement.ChooseAction(hero.Id, "Move", roster, 3);
        Check(movement.ActionFor(hero.Id).MovementDiameter == 13.5, "Two crouching moves");
        movement.SetStance(hero.Id, "Prone", roster);
        Check(
            movement.ActionFor(hero.Id).MovementDiameter == 7.5,
            "Prone quarters movement allowance"
        );
        var restoredMovement = new Encounter();
        restoredMovement.Restore(movement.Snapshot(), roster);
        Check(
            restoredMovement.MovementRanges(roster).Single().Diameter == 7.5,
            "Stance movement survives reload"
        );
        var origin = movement.ActionFor(hero.Id).TurnOriginColumn;
        movement.SetTarget(hero.Id, enemy.Id, roster);
        movement.SetTarget(hero.Id, enemy.Id, roster);
        movement.SetTarget(hero.Id, enemy.Id, roster);
        movement.ResolveActions(hero.Id, roster);
        movement.ResetActions(hero.Id, roster);
        var reset = movement.ActionFor(hero.Id);
        Check(
            reset.MinorCount == 0
                && reset.MajorAction is null
                && reset.MovementDiameter is null
                && movement.MovementRanges(roster).Count == 0,
            "Reset clears all selections and range circles"
        );
        Check(
            reset.Stance == "Prone"
                && reset.TargetId == enemy.Id
                && reset.TurnOriginColumn == origin,
            "Reset retains stance, target and turn origin"
        );
        movement.ChooseAction(hero.Id, "Ranged Attack", roster);
        movement.SetTarget(hero.Id, enemy.Id, roster);
        movement.ResolveActions(hero.Id, roster);
        movement.ResetActions(hero.Id, roster);
        Check(movement.ActionFor(hero.Id).MajorAction is null, "Reset clears selected major");
        Check(
            loadout.TargetBand(
                new CombatantActionState(BeforeMajorActions: ["Aim"]),
                hero,
                farEnemy
            )
                is null,
            "Aim alone has no range band"
        );
        var aimSummaryEncounter = Fresh();
        aimSummaryEncounter.ChooseAction(hero.Id, "Aim", roster);
        aimSummaryEncounter.SetTarget(hero.Id, enemy.Id, roster);
        var aimSummary = CombatActionSummary.Create(aimSummaryEncounter, hero, roster, loadout)!;
        Check(
            !aimSummary.Rows.Single(r => r.Label == "Target").Value.Contains("Range"),
            "Summary hides range until ranged attack selected"
        );
        var combinedAim = Fresh();
        combinedAim.ChooseAction(hero.Id, "Aim", roster);
        combinedAim.ChooseAction(hero.Id, "Aim", roster, 2);
        combinedAim.ResolveActions(1, roster);
        combinedAim.Next(roster);
        combinedAim.Next(roster);
        combinedAim.ChooseAction(hero.Id, "Ranged Attack", roster);
        combinedAim.ChooseAction(hero.Id, "Aim", roster, 3);
        var combinedSummary = CombatActionSummary.Create(combinedAim, hero, roster, loadout)!;
        Check(
            !combinedSummary.Rows.Any(r => r.Label == "Aim")
                && combinedAim.ActionFor(1).RangedAimBonus == 2
                && combinedAim.ActionFor(1).AimBonus == 1,
            "Aim calculation remains correct without a summary row"
        );
        combinedAim.ResetActions(hero.Id, roster);
        Check(
            combinedAim.ActionFor(1).AimBonus == 2 && combinedAim.ActionFor(1).RowAction(1) is null,
            "Carried Aim stays separate from this turn's rows"
        );
        Check(!summary.Rows.Any(r => r.Label == "Aim"), "No Aim row for zero bonuses");
        var attackerA = new SceneCombatant(
            101,
            101,
            "Attacker A",
            false,
            false,
            true,
            0,
            0,
            "777777"
        );
        var attackerB = new SceneCombatant(
            102,
            102,
            "Attacker B",
            false,
            false,
            true,
            2,
            0,
            "777777"
        );
        var defender = new SceneCombatant(103, 103, "Defender", true, false, true, 4, 2, "777777");
        var reactionRoster = new[] { attackerA, attackerB, defender };
        var reactions = new Encounter();
        reactions.Begin(
            reactionRoster,
            true,
            true,
            0,
            new Dictionary<int, int> { [101] = 20, [102] = 10 },
            () => 7
        );
        reactions.ChooseAction(101, "Ranged Attack", reactionRoster);
        reactions.SetTarget(101, 103, reactionRoster);
        reactions.SetTargetReaction(101, "Dodge", reactionRoster);
        reactions.SetTargetReaction(101, "Dodge", reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 0
                && reactions.MovementRanges(reactionRoster).Count == 0,
            "Dodge selection remains pending and has no dive circle"
        );
        reactions.SetTargetReaction(101, "Parry", reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 0,
            "Editing a reaction does not double count"
        );
        reactions.SetTargetReaction(101, "None", reactionRoster);
        Check(reactions.ActionFor(103).ReactionCount == 0, "None undoes pending reaction");
        reactions.SetTargetReaction(101, "Dive for Cover", reactionRoster);
        var dive = reactions.MovementRanges(reactionRoster).Single();
        Check(
            dive.Id == 103 && dive.Column == 4 && dive.Row == 2 && dive.Diameter == 4.5,
            "Dive circle is three squares centred on target"
        );
        reactions.SetTargetReactionStance(101, "Crouching", reactionRoster);
        var coverSummary = CombatActionSummary.Create(reactions, attackerA, reactionRoster, null)!;
        Check(
            !coverSummary.Rows.Any(r => r.Label is "Aim" or "Target Reaction" or "Status"),
            "Combatant summary omits action-only details"
        );
        Check(
            reactions.ActionFor(103).Stance == "Standing"
                && reactions.ActionFor(101).TargetReactionStance == "Crouching",
            "Target reaction stance remains pending"
        );
        reactions.SetTargetReaction(101, "Dive for Prone", reactionRoster);
        Check(
            reactions.ActionFor(103).Stance == "Standing"
                && reactions.ActionFor(101).TargetReactionStance == "Prone"
                && reactions.ActionFor(103).ReactionCount == 0,
            "Dive for Prone defaults to prone without another count"
        );
        var reactionSnapshot = JsonSerializer.Deserialize<EncounterSnapshot>(
            JsonSerializer.Serialize(reactions.Snapshot())
        )!;
        var resumedReactions = new Encounter();
        resumedReactions.Restore(reactionSnapshot, reactionRoster);
        Check(
            resumedReactions.ActionFor(103).ReactionCount == 0
                && resumedReactions.ActionFor(101).TargetReaction == "Dive for Prone"
                && resumedReactions.MovementRanges(reactionRoster).Single().Diameter == 4.5,
            "Reaction state, count, stance and circle survive reload"
        );
        Check(
            !reactions
                .MovementRanges([attackerA, attackerB, defender with { IsVisible = false }])
                .Single()
                .IsVisible,
            "Hidden dive circle not published"
        );
        reactions.ResolveActions(101, reactionRoster);
        reactions.ResolveActions(101, reactionRoster);
        Check(
            reactions.ActionFor(103).Stance == "Prone"
                && reactions.ActionFor(103).ReactionCount == 1,
            "Resolution commits target stance and reaction exactly once"
        );
        reactions.Next(reactionRoster);
        Check(
            reactions.SelectedId == 102
                && reactions.ActionFor(103).ReactionCount == 1
                && reactions.MovementRanges(reactionRoster).Count == 0,
            "Defence penalty survives attacker end; dive circle clears"
        );
        reactions.ChooseAction(102, "Melee Attack", reactionRoster);
        reactions.SetTarget(102, 103, reactionRoster);
        reactions.SetTargetReaction(102, "Parry", reactionRoster);
        reactions.ResolveActions(102, reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 2,
            "Reactions from multiple attacks accumulate"
        );
        reactions.Next(reactionRoster);
        Check(
            reactions.SelectedId == 103 && reactions.ActionFor(103).ReactionCount == 2,
            "Penalty retained during target's next turn"
        );
        var defenderSummary = CombatActionSummary.Create(
            reactions,
            defender,
            reactionRoster,
            null
        )!;
        Check(
            defenderSummary.Rows.Single(r => r.Label == "Reactions Made").Value
                == "2 Reactions (DM -2)",
            "Cumulative reaction modifier in summary"
        );
        reactions.ResetActions(103, reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 2,
            "Resetting action choices does not clear reaction penalty"
        );
        reactions.Next(reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 0
                && CombatActionSummary
                    .Create(reactions, defender, reactionRoster, null)!
                    .Rows.Single(r => r.Label == "Reactions Made")
                    .Value == "None",
            "Penalty clears after target finishes turn"
        );
        reactions.ChooseAction(101, "Ranged Attack", reactionRoster);
        reactions.SetTarget(101, 103, reactionRoster);
        reactions.SetTargetReaction(101, "Dodge", reactionRoster);
        reactions.SetTarget(101, null, reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 0
                && reactions.ActionFor(101).TargetReaction == "None",
            "Changing target releases pending reaction"
        );
        reactions.SetTarget(101, 103, reactionRoster);
        reactions.SetTargetReaction(101, "Dive for Cover", reactionRoster);
        reactions.ResetActions(101, reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 0
                && reactions.MovementRanges(reactionRoster).Count == 0,
            "Reset removes pending reaction and circle"
        );
        reactions.ChooseAction(101, "Melee Attack", reactionRoster);
        reactions.SetTarget(101, 103, reactionRoster);
        reactions.SetTargetReaction(101, "Dodge", reactionRoster);
        reactions.ChooseAction(101, "Leadership", reactionRoster);
        Check(
            reactions.ActionFor(103).ReactionCount == 0
                && reactions.ActionFor(101).TargetReaction == "None",
            "Nonattack cancels pending reaction"
        );
        var draft = Fresh();
        draft.ChooseAction(1, "Change Stance", roster);
        draft.SetStance(1, "Prone", roster);
        Check(
            draft.ActionFor(1).Stance == "Standing" && draft.ActionFor(1).SelectedStance == "Prone",
            "Actor stance is a preview until Resolve"
        );
        var draftReload = new Encounter();
        draftReload.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(draft.Snapshot())
            )!,
            roster
        );
        Check(
            draftReload.ActionFor(1).Stance == "Standing"
                && draftReload.ActionFor(1).PendingStance == "Prone",
            "Unresolved stance survives reload without applying"
        );
        draftReload.ResolveActions(1, roster);
        Check(
            draftReload.ActionFor(1).Stance == "Prone" && draftReload.ActionFor(1).ActionsResolved,
            "Resolve applies actor stance"
        );
        draftReload.ResetActions(1, roster);
        Check(
            draftReload.ActionFor(1).Stance == "Prone" && !draftReload.ActionFor(1).ActionsResolved,
            "Reset clears choices while retaining resolved stance"
        );
        var abandoned = Fresh();
        abandoned.ChooseAction(1, "Aim", roster);
        abandoned.Next(roster);
        abandoned.Next(roster);
        Check(abandoned.ActionFor(1).CarriedAimBonus == 0, "Unresolved Aim does not carry");
        var appliedAgain = new Encounter();
        appliedAgain.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(resumedReactions.Snapshot())
            )!,
            reactionRoster
        );
        appliedAgain.ResolveActions(101, reactionRoster);
        var resolvedReload = new Encounter();
        resolvedReload.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(appliedAgain.Snapshot())
            )!,
            reactionRoster
        );
        resolvedReload.ResolveActions(101, reactionRoster);
        Check(
            resolvedReload.ActionFor(103).ReactionCount == 1
                && resolvedReload.ActionFor(103).Stance == "Prone",
            "Resolving after reload cannot double-apply reactions"
        );
        resolvedReload.ResetActions(101, reactionRoster);
        Check(
            resolvedReload.ActionFor(103).ReactionCount == 1
                && resolvedReload.ActionFor(103).Stance == "Prone",
            "Reset does not undo resolved target effects"
        );
        var statusEncounter = Fresh();
        statusEncounter.SetCoverStatus(1, true, true, roster);
        Check(
            statusEncounter.ActionFor(1).SelectedBehindCover
                && statusEncounter.ActionFor(1).SelectedHiding,
            "Selecting Hiding also selects Behind Cover"
        );
        Check(
            !statusEncounter.ActionFor(1).Hiding && statusEncounter.ActionFor(1).SelectedHiding,
            "Hiding is pending until resolved"
        );
        statusEncounter.ResetActions(1, roster);
        Check(
            !statusEncounter.ActionFor(1).SelectedHiding,
            "Reset discards uncommitted cover status"
        );
        statusEncounter.SetCoverStatus(1, true, true, roster);
        statusEncounter.ResolveActions(1, roster);
        Check(
            statusEncounter.ActionFor(1).BehindCover && statusEncounter.ActionFor(1).Hiding,
            "GM-selected cover and hiding can resolve without other actions"
        );
        statusEncounter.ResetActions(1, roster);
        Check(
            !statusEncounter.CanChooseAction(1, "Ranged Attack")
                && !statusEncounter.CanChooseAction(1, "Melee Attack"),
            "Hiding disables both attack choices"
        );
        var hiddenAttackRejected = false;
        try
        {
            statusEncounter.ChooseAction(1, "Ranged Attack", roster);
        }
        catch (ArgumentException)
        {
            hiddenAttackRejected = true;
        }
        Check(
            hiddenAttackRejected && statusEncounter.CanChooseAction(1, "Leadership"),
            "Core blocks hidden attacks but allows nonattacks"
        );
        statusEncounter.Next(roster);
        statusEncounter.Next(roster);
        Check(
            statusEncounter.Round == 2 && statusEncounter.ActionFor(1).Hiding,
            "Hiding persists across turns and rounds until breaking cover"
        );
        var statusRestore = new Encounter();
        statusRestore.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(statusEncounter.Snapshot())
            )!,
            roster
        );
        Check(
            statusRestore.ActionFor(1).Hiding && statusRestore.ActionFor(1).BehindCover,
            "Cover and hiding survive reload"
        );
        Check(
            !CombatActionSummary
                .Create(statusRestore, hero, roster, null)!
                .Rows.Any(r => r.Label == "Status"),
            "Status row removed from Combatant Summary"
        );
        statusEncounter.SetCoverStatus(1, false, false, roster);
        statusEncounter.ChooseAction(1, "Ranged Attack", roster);
        statusEncounter.SetTarget(1, 2, roster);
        statusEncounter.ResolveActions(1, roster);
        Check(
            !statusEncounter.ActionFor(1).Hiding && !statusEncounter.ActionFor(1).BehindCover,
            "Breaking cover commits before attacking"
        );
        var covering = Fresh();
        covering.ChooseAction(1, "Ranged Attack", roster);
        covering.SetTarget(1, 2, roster);
        covering.SetTargetReaction(1, "Dive for Cover", roster);
        Check(!covering.ActionFor(2).BehindCover, "Dive selection does not apply cover early");
        covering.ResolveActions(1, roster);
        Check(
            covering.ActionFor(2).BehindCover && covering.ActionFor(2).Hiding,
            "Dive for Cover sets hiding automatically"
        );
        var trackerWeapon = new CharacterEquipmentDetails
        {
            Equipped = true,
            SmartTracker = true,
            LaserSight = true,
            HolographicSight = true,
            Phud = true,
            Equipment = new() { Kind = EquipmentKind.Weapon, Range = 100 },
        };
        var trackerLoadout = new CombatLoadout([trackerWeapon]);
        Check(
            trackerLoadout.HasSmartTracker
                && trackerWeapon.AttachmentSummary
                    == "Laser Sights, Holographic Sights, P-HUD, Smart Tracker (Intelligent Weapon)",
            "Corrected weapon option labels and equipped Smart Tracker"
        );
        void RecordFutureHit(Encounter value)
        {
            var snapshot = value.Snapshot();
            var states = new Dictionary<int, CombatantActionState>(snapshot.Actions ?? []);
            states[1] = value.ActionFor(1) with { TargetId = 2, TargetHasBeenHit = true };
            value.Restore(snapshot with { Actions = states }, roster);
        }
        var tagged = Fresh();
        tagged.ChooseAction(1, "Aim", roster);
        tagged.SetTarget(1, 2, roster);
        Check(!tagged.ActionFor(1).TargetTagged, "Tag not applied during selection");
        tagged.ResolveActions(1, roster, trackerLoadout.HasSmartTracker);
        Check(!tagged.ActionFor(1).TargetTagged, "Aim never automatically tags a target");
        tagged.ResetActions(1, roster);
        Check(
            !tagged.ActionFor(1).TargetHasBeenHit && !tagged.CanChooseAction(1, "Tag Target", true),
            "Tag Target waits for a future hit result"
        );
        RecordFutureHit(tagged);
        tagged.ChooseAction(1, "Tag Target", roster, smartTracker: true);
        Check(
            CombatActionSummary
                .Create(tagged, hero, roster, trackerLoadout, true)!
                .Actions.Select(a => (a.Label, a.Value))
                .SequenceEqual(
                    new[]
                    {
                        ("Minor Before", "Tag Target"),
                        ("Major Action", "Do nothing"),
                        ("Minor After", "None"),
                    }
                ),
            "Cast action rows show each row's chosen action"
        );
        tagged.ResolveActions(1, roster, true);
        Check(
            tagged.ActionFor(1).TargetTagged && tagged.ActionFor(1).MinorCount == 1,
            "Explicit confirmed Tag Target costs one minor action"
        );
        var taggedRestore = new Encounter();
        taggedRestore.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(tagged.Snapshot())
            )!,
            roster
        );
        Check(taggedRestore.ActionFor(1).TargetTagged, "Target tag survives reload");
        taggedRestore.ResetActions(1, roster);
        taggedRestore.SetTarget(1, 3, [hero, enemy, enemy with { Id = 3 }]);
        Check(
            !taggedRestore.ActionFor(1).TargetTagged,
            "Selecting a different target clears the old tag"
        );
        tagged.ResetActions(1, roster);
        tagged.SetTarget(1, 2, roster);
        Check(tagged.ActionFor(1).TargetTagged, "Reset retains the current target tag");
        tagged.SetTarget(1, null, roster);
        Check(!tagged.ActionFor(1).TargetHasBeenHit, "Changing target clears the hit record");
        Check(!tagged.ActionFor(1).TargetTagged, "Changing or clearing target removes tag");
        trackerWeapon.Equipped = false;
        Check(!trackerLoadout.HasSmartTracker, "Unequipped Smart Tracker does not grant tagging");
        Check(
            !CombatActionSummary
                .Create(tagged, hero, roster, trackerLoadout, true)!
                .Actions.Any(a => a.Value == "Tag Target"),
            "Cast shows no Tag Target once it is no longer chosen"
        );
        tagged.ChooseAction(1, "Ranged Attack", roster);
        tagged.SetTarget(1, 2, roster);
        tagged.ResolveActions(1, roster, trackerLoadout.HasSmartTracker);
        Check(!tagged.ActionFor(1).TargetTagged, "Ordinary weapons cannot tag targets");
        var manual = Fresh();
        manual.SetCoverStatus(1, false, true, roster);
        manual.SetElevated(1, true, roster);
        manual.ResolveActions(1, roster);
        Check(
            manual.ActionFor(1).BehindCover
                && manual.ActionFor(1).Hiding
                && manual.ActionFor(1).Elevated,
            "Hiding and Elevated are independent GM flags"
        );
        manual.ResetActions(1, roster);
        manual.SetCoverStatus(1, true, false, roster);
        manual.ResolveActions(1, roster);
        Check(
            manual.ActionFor(1).BehindCover
                && !manual.ActionFor(1).Hiding
                && manual.ActionFor(1).Elevated,
            "Unchecking Hiding leaves other flags unchanged"
        );
        var flagsReload = new Encounter();
        flagsReload.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(manual.Snapshot())
            )!,
            roster
        );
        Check(
            flagsReload.ActionFor(1).Elevated && flagsReload.ActionFor(1).BehindCover,
            "Elevated and independent statuses persist"
        );
        var shotOnly = Fresh();
        shotOnly.ChooseAction(1, "Ranged Attack", roster);
        shotOnly.SetTarget(1, 2, roster);
        shotOnly.ResolveActions(1, roster, true);
        Check(
            !shotOnly.ActionFor(1).TargetTagged,
            "Ranged Attack never automatically tags a target"
        );
        var noTracker = Fresh();
        noTracker.SetTarget(1, 2, roster);
        RecordFutureHit(noTracker);
        Check(
            !noTracker.CanChooseAction(1, "Tag Target")
                && noTracker.CanChooseAction(1, "Tag Target", true),
            "Tag Target availability requires Smart Tracker"
        );
        Check(
            CombatActionChoices.Major[3] == "Reload (slow)"
                && CombatActionChoices.Major[4] == "Skill Check",
            "Reload actions align on fourth row"
        );
        var hiddenMinor = Fresh();
        hiddenMinor.ChooseAction(1, "Aim", roster);
        hiddenMinor.SetTarget(1, 2, roster);
        RecordFutureHit(hiddenMinor);
        hiddenMinor.ChooseAction(1, "Tag Target", roster, 3, true);
        hiddenMinor.SetCoverStatus(1, false, true, roster);
        Check(
            !hiddenMinor.CanChooseAction(1, "Aim")
                && !hiddenMinor.CanChooseAction(1, "Tag Target", true),
            "Hiding disables Aim and Tag Target"
        );
        Check(
            hiddenMinor.ActionFor(1).MinorCount == 0,
            "Checking Hiding clears already selected Aim and Tag Target"
        );
        hiddenMinor.ResolveActions(1, roster);
        hiddenMinor.ResetActions(1, roster);
        hiddenMinor.SetCoverStatus(1, false, false, roster);
        Check(
            hiddenMinor.CanChooseAction(1, "Aim")
                && !hiddenMinor.CanChooseAction(1, "Tag Target", true),
            "Unchecking Hiding restores Aim but cleared targets must be hit again before tagging"
        );
        static bool Refused(Action change)
        {
            try
            {
                change();
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }
        var priority = Fresh();
        priority.ChooseAction(1, "Ranged Attack", roster);
        priority.ChooseAction(1, "Move", roster);
        Check(
            priority.ActionFor(1).MajorAction == "Ranged Attack"
                && priority.ActionFor(1).MoveSelections == 1
                && priority.ActionFor(1).RowEnabled(1)
                && !priority.ActionFor(1).RowEnabled(3),
            "A minor action before a major action closes Minor After"
        );
        Check(
            Refused(() => priority.ChooseAction(1, "Aim", roster, 3))
                && priority.ActionFor(1).RowAction(3) is null,
            "A closed row refuses an action"
        );
        priority.ChooseAction(1, "Move", roster);
        Check(
            priority.ActionFor(1).MoveSelections == 1,
            "Choosing the same action again keeps it: nothing stacks or toggles"
        );
        priority.ClearAction(1, 1, roster);
        Check(
            priority.ActionFor(1).MajorAction == "Ranged Attack"
                && priority.ActionFor(1).MinorCount == 0
                && priority.MovementRanges(roster).Count == 0
                && priority.ActionFor(1).RowEnabled(1)
                && priority.ActionFor(1).RowEnabled(3),
            "None reopens both minor rows and keeps the major action"
        );
        priority.ChooseAction(1, "Aim", roster, 3);
        Check(
            priority.ActionFor(1).RowAction(3) == "Aim"
                && priority.ActionFor(1).MinorCount == 1
                && !priority.ActionFor(1).RowEnabled(1),
            "A minor action after a major action closes Minor Before"
        );
        priority.ChooseAction(1, "Other", roster, 3);
        Check(
            priority.ActionFor(1).MinorCount == 1
                && priority.ActionFor(1).RowAction(3) == "Other"
                && !priority.ActionFor(1).IsSelected("Aim")
                && priority.ActionFor(1).MajorAction == "Ranged Attack",
            "A row holds one action, so a new choice replaces the old one"
        );
        priority.ClearAction(1, 2, roster);
        Check(
            priority.ActionFor(1).MajorAction is null
                && priority.ActionFor(1).RowEnabled(1)
                && priority.ActionFor(1).RowEnabled(3),
            "Do nothing opens both minor rows"
        );
        priority.ChooseAction(1, "Aim", roster, 1);
        priority.ChooseAction(1, "Aim", roster, 2);
        Check(
            priority.ActionFor(1).MajorAction is null
                && priority.ActionFor(1).RowAction(2) == "Aim"
                && priority.ActionFor(1).MinorCount == 3
                && priority.ActionFor(1).RowEnabled(1)
                && priority.ActionFor(1).RowEnabled(3)
                && priority.ActionFor(1).SequenceSummary == "Aim → Aim → Other"
                && priority.ActionFor(1).AimBonus == 0,
            "A minor action in the Major Action row makes three minor actions, in row order"
        );
        var threeMinors = new Encounter();
        threeMinors.Restore(
            JsonSerializer.Deserialize<EncounterSnapshot>(
                JsonSerializer.Serialize(priority.Snapshot())
            )!,
            roster
        );
        Check(
            new[] { 1, 2, 3 }
                .Select(threeMinors.ActionFor(1).RowAction)
                .SequenceEqual(new[] { "Aim", "Aim", "Other" }),
            "Three minor actions keep their rows across a reload"
        );
        priority.ChooseAction(1, "Melee Attack", roster);
        Check(
            priority.ActionFor(1).MajorAction == "Melee Attack"
                && priority.ActionFor(1).RowAction(1) == "Aim"
                && priority.ActionFor(1).RowAction(3) is null
                && !priority.ActionFor(1).RowEnabled(3),
            "A major action chosen over two minor actions keeps Minor Before and clears Minor After"
        );
        var copied = Fresh();
        Check(
            copied.ActionFor(1).CopyableAction(2) is null
                && copied.ActionFor(1).CopyableAction(3) is null,
            "Nothing to copy from an empty row"
        );
        copied.ChooseAction(1, "Move", roster);
        Check(
            copied.ActionFor(1).CopyableAction(2) == "Move"
                && copied.ActionFor(1).CopyableAction(3) is null,
            "A row copies the minor action from the row above"
        );
        copied.ChooseAction(1, copied.ActionFor(1).CopyableAction(2)!, roster, 2);
        copied.ChooseAction(1, copied.ActionFor(1).CopyableAction(3)!, roster, 3);
        Check(
            copied.ActionFor(1).MoveCount == 3 && copied.ActionFor(1).MovementDiameter == 37.5,
            "Three Moves are three rows of Move"
        );
        copied.ChooseAction(1, "Ranged Attack", roster);
        Check(
            copied.ActionFor(1).CopyableAction(3) is null,
            "A major action is never copied into Minor After"
        );
        var quickAim = Fresh();
        quickAim.ChooseAction(1, "Move", roster);
        quickAim.AimUnsetActions(1, roster);
        Check(
            quickAim.ActionFor(1).SequenceSummary == "Move → Aim → Aim"
                && quickAim.ActionFor(1).AimBonus == 2,
            "The Aim quickAim selector fills every row with nothing chosen"
        );
        quickAim.ChooseAction(1, "Ranged Attack", roster);
        Check(
            quickAim.ActionFor(1).SequenceSummary == "Move → Ranged Attack"
                && !quickAim.ActionFor(1).RowEnabled(3),
            "The attack quickAim selector keeps Minor Before and clears Minor After"
        );
        quickAim.ResetActions(1, roster);
        quickAim.ChooseAction(1, "Ranged Attack", roster);
        quickAim.AimUnsetActions(1, roster);
        Check(
            quickAim.ActionFor(1).SequenceSummary == "Aim → Ranged Attack"
                && quickAim.ActionFor(1).RangedAimBonus == 1,
            "With a major action the Aim quickAim selector aims once, before it"
        );
        quickAim.SetCoverStatus(1, false, true, roster);
        Check(
            Refused(() => quickAim.AimUnsetActions(1, roster)),
            "No Aim quickAim selector while Hiding"
        );
        var stacked = Fresh();
        var stackedSnapshot = stacked.Snapshot();
        stacked.Restore(
            stackedSnapshot with
            {
                Actions = new Dictionary<int, CombatantActionState>(stackedSnapshot.Actions!)
                {
                    [1] = stacked.ActionFor(1) with
                    {
                        CarriedAimBonus = 3,
                        BeforeMajorActions = ["Aim"],
                        AfterMajorActions = ["Aim", "Aim"],
                    },
                    [2] = stacked.ActionFor(2) with
                    {
                        MajorAction = "Ranged Attack",
                        BeforeMajorActions = ["Move", "Move"],
                        AfterMajorActions = ["Aim"],
                    },
                },
            },
            roster
        );
        Check(
            new[] { 1, 2, 3 }
                .Select(stacked.ActionFor(1).RowAction)
                .SequenceEqual(new[] { "Aim", "Aim", "Aim" })
                && stacked.ActionFor(1).AimBonus == 6
                && stacked.ActionFor(2).SequenceSummary == "Move → Ranged Attack",
            "An older save with stacked minor actions loads as one action per row"
        );
        Console.WriteLine(
            "One action per row, open and closed rows, copying, quick selectors, Aim-Shoot/Shoot-Aim, sequence persistence, older stacked saves, generic Tactics and initiative Effects passed."
        );
    }
}
