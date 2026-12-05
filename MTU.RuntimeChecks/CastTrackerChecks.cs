using System.Text.Json;
using MTU.Core;

/// <summary>The player tracker rows sent to the Cast View must always be ones its validator
/// (validPlayerCombatant in BattlemapPresentationSync.js) accepts. A row it refuses used to stop
/// the whole Cast View from updating.</summary>
public static class CastTrackerChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        // The rules the Cast View's validator applies to one tracker row.
        static void CheckRows(
            Encounter encounter,
            IReadOnlyList<SceneCombatant> entries,
            string when
        )
        {
            foreach (var row in encounter.PlayerTracker(entries))
            {
                var name = $"{when}: {row.Name}";
                Check(row.Id > 0 && row.CharacterId > 0 && row.IsVisible, $"{name} is identified");
                Check(row.HealthWidth is >= 0 and <= 100, $"{name} has a health width of 0 to 100");
                Check(
                    row.HealthColour is "green" or "orange" or "red",
                    $"{name} has a health colour"
                );
                if (row.IsNpc)
                {
                    Check(
                        row
                            is {
                                CurrentHp: null,
                                CurrentStrength: null,
                                CurrentDexterity: null,
                                CurrentEndurance: null,
                                OriginalStrength: null,
                                OriginalDexterity: null,
                                OriginalEndurance: null
                            },
                        $"{name} keeps NPC hit points and characteristics private"
                    );
                    continue;
                }
                Check(
                    row
                        is {
                            CurrentHp: >= 0,
                            CurrentStrength: >= 0,
                            CurrentDexterity: >= 0,
                            CurrentEndurance: >= 0
                        },
                    $"{name} has current characteristics"
                );
                Check(
                    row.CurrentStrength + row.CurrentDexterity + row.CurrentEndurance
                        == row.CurrentHp,
                    $"{name} has characteristics that add up to its hit points"
                );
                Check(
                    row.CurrentStrength <= row.OriginalStrength
                        && row.CurrentDexterity <= row.OriginalDexterity
                        && row.CurrentEndurance <= row.OriginalEndurance,
                    $"{name} has no current characteristic above its original"
                );
            }
        }

        var hero = new SceneCombatant(1, 1, "Hero", false, false, true, 0, 0, "7A7777");
        var second = new SceneCombatant(2, 2, "Second", false, false, true, 1, 0, "89A777");
        var guard = new SceneCombatant(3, 3, "Guard", true, false, true, 2, 0, "777777");
        var hidden = new SceneCombatant(4, 4, "Hidden", true, false, false, 3, 0, "777777");
        var beast = new SceneCombatant(
            5,
            5,
            "Beast",
            true,
            false,
            true,
            4,
            0,
            IsAnimal: true,
            AnimalName: "Beast",
            AnimalHits: 20
        );
        var roster = new[] { hero, second, guard, hidden, beast };

        var encounter = new Encounter();
        CheckRows(encounter, roster, "Before an encounter");
        Check(
            encounter.PlayerTracker(roster).All(r => r.Id != hidden.Id),
            "Hidden combatants are never in the player tracker"
        );
        encounter.Begin(
            roster,
            true,
            true,
            0,
            new Dictionary<int, int> { [1] = 3, [2] = 1 },
            () => 7
        );
        CheckRows(encounter, roster, "At full health");
        foreach (var entry in roster)
            for (var hp = Encounter.MaximumHp(entry); hp >= 0; hp--)
            {
                encounter.SetHp(entry.Id, hp, roster);
                CheckRows(encounter, roster, $"{entry.Name} at {hp} HP");
                if (hp == 0)
                    encounter.SetHp(entry.Id, Encounter.MaximumHp(entry), roster);
            }
        CheckRows(encounter, roster, "Healed");

        // The alpha-test failure (5 Dec 2026): health saved while the Hero had STR 7, DEX 10 and
        // END 7, then STR was lowered to 6 and END raised to 8 on the sheet.
        encounter.SetHp(hero.Id, 23, roster);
        encounter.SetHp(hero.Id, 24, roster);
        Check(
            encounter.Health(hero) is { Strength: 7, Dexterity: 10, Endurance: 7 },
            "Health that has changed is saved with the encounter"
        );
        var saved = JsonSerializer.Deserialize<EncounterSnapshot>(
            JsonSerializer.Serialize(encounter.Snapshot())
        )!;
        var edited = roster
            .Select(e =>
                e.Id == hero.Id ? e with { Upp = "6A8777" }
                : e.Id == second.Id ? e with { Upp = "322777" }
                : e.Id == beast.Id ? e with { AnimalHits = 12 }
                : e
            )
            .ToArray();
        var reopened = new Encounter();
        reopened.Restore(saved, edited);
        var heroNow = edited.Single(e => e.Id == hero.Id);
        Check(
            reopened.Health(heroNow) is { Strength: 6, Dexterity: 10, Endurance: 7 },
            "Saved health is capped by a characteristic lowered since, and not raised by one raised since"
        );
        Check(reopened.Hp(heroNow) == 23, "Capped health totals the capped characteristics");
        var beastNow = edited.Single(e => e.Id == beast.Id);
        Check(
            reopened.Hp(beastNow) <= beastNow.AnimalHits,
            "An animal's saved Hits are capped by its Hits now"
        );
        CheckRows(reopened, edited, "After characteristics were lowered");
        // The same edit made while the scene is open: the roster reloads but the encounter stays.
        CheckRows(encounter, edited, "After characteristics were lowered mid-encounter");
        foreach (var entry in edited)
        {
            reopened.SetHp(entry.Id, Encounter.MaximumHp(entry), edited);
            CheckRows(reopened, edited, $"{entry.Name} healed after the edit");
            Check(
                reopened.Hp(entry) == Encounter.MaximumHp(entry),
                $"{entry.Name} can be healed to the new maximum"
            );
            reopened.SetHp(entry.Id, 1, edited);
            CheckRows(reopened, edited, $"{entry.Name} damaged after the edit");
        }
        Console.WriteLine(
            "Cast tracker rows stay valid for the Cast View, including health saved before a characteristic was lowered."
        );
    }
}
