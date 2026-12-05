using System.Text.Json;
using MTU.Core;

/// <summary>Bulky, Very Bulky, Smart, Smasher, Dangerous and Very Dangerous weapons.</summary>
public static class WeaponTraitChecks
{
    public static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        // Reading the traits.
        Check(
            WeaponTraits.Bulky("AP 4, Bulky, Smasher")
                && !WeaponTraits.VeryBulky("AP 4, Bulky, Smasher")
                && WeaponTraits.VeryBulky("Smasher, very  bulky")
                && !WeaponTraits.Bulky("Smasher, Very Bulky")
                && !WeaponTraits.Bulky("")
                && !WeaponTraits.Bulky(null),
            "Bulky and Very Bulky are told apart, in any letter case"
        );
        Check(
            WeaponTraits.ExplodesAtEffect("Dangerous") == -5
                && WeaponTraits.ExplodesAtEffect("Blast 5, Very Dangerous") == -3
                && WeaponTraits.ExplodesAtEffect("Auto 2") is null
                && WeaponTraits.Smart("Smart, Blast 6")
                && !WeaponTraits.Smart("Smartish")
                && WeaponTraits.Smasher("Bulky, Smasher"),
            "Dangerous explodes at Effect -5 and Very Dangerous at -3"
        );
        Check(
            WeaponTraits.BulkyDm("Bulky", 0) == -1
                && WeaponTraits.BulkyDm("Bulky", -1) == -2
                && WeaponTraits.BulkyDm("Bulky", 1) == 0
                && WeaponTraits.BulkyDm("Bulky", 3) == 0
                && WeaponTraits.BulkyDm("Very Bulky", 0) == -2
                && WeaponTraits.BulkyDm("Very Bulky", 1) == -1
                && WeaponTraits.BulkyDm("Very Bulky", 2) == 0
                && WeaponTraits.BulkyDm("Very Bulky", -2) == -4
                && WeaponTraits.BulkyDm("Auto 3", -2) == 0,
            "The Bulky DM is the STR DM's shortfall against +1, and against +2 for Very Bulky"
        );
        Check(
            WeaponTraits.SmartDm(12, 10) == 2
                && WeaponTraits.SmartDm(12, 14) == 1
                && WeaponTraits.SmartDm(12, 12) == 1
                && WeaponTraits.SmartDm(15, 2) == 6,
            "The Smart DM is the TL difference, kept from +1 to +6"
        );

        // In the attack modifiers.
        var skills = new CharacterSkill[]
        {
            new(0, 1, "Gun Combat (Slug)", 1),
            new(0, 1, "Melee (Bludgeon)", 1),
        };
        SceneCombatant Shooter(string upp, bool npc = false) =>
            new(1, 1, "Shooter", npc, false, true, 0, 0, upp, Skills: skills);
        var target = new SceneCombatant(
            2,
            2,
            "Target",
            true,
            false,
            true,
            1,
            0,
            "777777",
            Skills: [new(0, 2, "Melee (Blade)", 2)]
        );
        static CombatLoadout Gun(string traits, int tl = 12) =>
            new([
                new CharacterEquipmentDetails
                {
                    Equipped = true,
                    Equipment = new()
                    {
                        Kind = EquipmentKind.Weapon,
                        Name = "Launcher",
                        Range = 100,
                        Damage = "3D",
                        Tl = tl,
                        RequiredSkill = "Gun Combat (Slug)",
                        Traits = traits,
                    },
                },
            ]);
        static CombatLoadout Hammer(string traits) =>
            new([
                new CharacterEquipmentDetails
                {
                    Equipped = true,
                    Equipment = new()
                    {
                        Kind = EquipmentKind.Weapon,
                        Name = "Hammer",
                        Damage = "4D",
                        RequiredSkill = "Melee (Bludgeon)",
                        Traits = traits,
                    },
                },
            ]);
        static CombatLoadout Armour(params (int Protection, int Tl)[] layers) =>
            new(
                layers
                    .Select(layer => new CharacterEquipmentDetails
                    {
                        Equipped = true,
                        Equipment = new()
                        {
                            Kind = EquipmentKind.Armour,
                            Name = $"Armour TL{layer.Tl}",
                            Protection = layer.Protection,
                            Tl = layer.Tl,
                        },
                    })
                    .ToArray()
            );
        Encounter Begun(SceneCombatant actor, string action, string? reaction = null)
        {
            var roster = new[] { actor, target };
            var encounter = new Encounter();
            encounter.Begin(roster, true, true, 0, new Dictionary<int, int> { [1] = 20 }, () => 7);
            encounter.ChooseAction(1, action, roster, 2);
            encounter.SetTarget(1, 2, roster);
            if (reaction is not null)
                encounter.SetTargetReaction(1, reaction, roster);
            return encounter;
        }
        AttackModifierSummary Modifiers(
            SceneCombatant actor,
            CombatLoadout loadout,
            string action = "Ranged Attack",
            string? reaction = null,
            CombatLoadout? worn = null
        ) =>
            AttackModifierCalculator.Calculate(
                Begun(actor, action, reaction),
                actor,
                [actor, target],
                loadout,
                loadoutFor: worn is null ? null : _ => worn
            )!;
        static int? Dm(AttackModifierSummary summary, string name) =>
            summary.Rows.FirstOrDefault(r => r.Name == name)?.Dm;

        var average = Shooter("777777");
        var weak = Shooter("577777");
        var sturdy = Shooter("977777");
        var mighty = Shooter("C77777");
        Check(
            Dm(Modifiers(average, Gun("Auto 2, Bulky")), "Bulky") == -1
                && Dm(Modifiers(weak, Gun("Bulky")), "Bulky") == -2
                && Dm(Modifiers(sturdy, Gun("Bulky")), "Bulky") is null
                && Dm(Modifiers(average, Gun("Auto 2")), "Bulky") is null,
            "A Bulky weapon gives a DM below STR 9 and none from STR 9"
        );
        Check(
            Dm(Modifiers(average, Gun("Very Bulky")), "Very Bulky") == -2
                && Dm(Modifiers(sturdy, Gun("Very Bulky")), "Very Bulky") == -1
                && Dm(Modifiers(mighty, Gun("Very Bulky")), "Very Bulky") is null
                && Dm(Modifiers(average, Gun("Very Bulky")), "Bulky") is null,
            "A Very Bulky weapon gives a DM below STR 12, under its own name"
        );
        Check(
            Dm(Modifiers(average, Hammer("Bulky, Smasher"), "Melee Attack"), "Bulky") == -1,
            "A Bulky melee weapon gives the DM too"
        );

        Check(
            Dm(Modifiers(average, Gun("Smart"), worn: Armour((5, 8), (12, 10))), "Smart") == 2
                && Dm(Modifiers(average, Gun("Smart"), worn: Armour((12, 10), (5, 8))), "Smart")
                    == 2,
            "Smart compares TLs with the armour layer of the highest base Protection"
        );
        Check(
            Dm(Modifiers(average, Gun("Smart"), worn: Armour((4, 14))), "Smart") == 1
                && Dm(Modifiers(average, Gun("Smart", 15), worn: Armour((4, 2))), "Smart") == 6
                && Dm(Modifiers(average, Gun("Smart"), worn: Armour()), "Smart") == 1
                && Dm(Modifiers(average, Gun("Smart")), "Smart") == 1
                && Dm(Modifiers(average, Gun("Auto 2"), worn: Armour((4, 2))), "Smart") is null,
            "Smart stays from +1 to +6, is +1 against no armour, and needs the trait"
        );

        var parried = Modifiers(average, Hammer(""), "Melee Attack", "Parry");
        var smashed = Modifiers(average, Hammer("Bulky, Smasher"), "Melee Attack", "Parry");
        Check(
            Dm(parried, "Target Parry") == -2
                && Dm(smashed, "Target Parry") is null
                && Dm(smashed, "Smasher — cannot be parried") == 0
                && smashed.Total == parried.Total + 2 - 1,
            "A Smasher weapon ignores the target's Parry"
        );

        // A Traveller's Smart row is cast with its other rows (Paul's choice, 6 Dec 2026).
        var castTraveller = CombatActionSummary.Create(
            Begun(average, "Ranged Attack"),
            average,
            [average, target],
            Gun("Smart"),
            player: true,
            loadoutFor: _ => Armour((4, 10))
        );
        Check(
            castTraveller?.AttackModifiers?.Rows.Any(r => r is { Name: "Smart", Dm: 2 }) == true,
            "The cast summary of a Traveller's Smart attack keeps the Smart row"
        );

        // A Smart weapon's row is the attacker's own: an NPC's rows are still never cast.
        var npc = Shooter("777777", npc: true);
        var cast = CombatActionSummary.Create(
            Begun(npc, "Ranged Attack"),
            npc,
            [npc, target with { IsNpc = false }],
            Gun("Smart"),
            player: true,
            loadoutFor: _ => Armour((4, 2))
        );
        Check(
            cast is { AttackModifiers: null, TargetAttackModifiers: null },
            "The cast summary of an NPC's Smart attack has no modifier rows"
        );

        // Exploding weapons.
        Check(
            new AttackOutcome(4, -1, null, 0, 0, ExplodesAtEffect: -5)
                is { WeaponExplodes: true, Hit: false }
                && !new AttackOutcome(5, -1, null, 0, 0, ExplodesAtEffect: -5).WeaponExplodes
                && new AttackOutcome(5, 0, null, 0, 0, ExplodesAtEffect: -3).WeaponExplodes
                && !new AttackOutcome(6, 0, null, 0, 0, ExplodesAtEffect: -3).WeaponExplodes
                && !new AttackOutcome(3, 0, null, 0, 0).WeaponExplodes,
            "A Dangerous weapon explodes at Effect -5 or worse, a Very Dangerous one at -3"
        );
        Check(
            new AttackOutcome(4, -1, null, 0, 0, ExplodesAtEffect: -5).AttackSummary
                == "Rolled 4 - 1 → 3 is a Miss — Weapon Explodes"
                && new AttackOutcome(7, -1, null, 0, 0, ExplodesAtEffect: -5).AttackSummary
                    == "Rolled 7 - 1 → 6 is a Miss",
            "The attack result says Weapon Explodes"
        );
        AttackResolution Shot(string traits, int roll)
        {
            var roster = new[] { average, target };
            var attack = Begun(average, "Ranged Attack")
                .BeginAttack(1, roster, Gun(traits), null, 0);
            attack.SetAttackRoll(roll, _ => 6);
            return attack;
        }
        var dangerous = Shot("Very Dangerous", 3);
        Check(
            dangerous.Outcome is { ExplodesAtEffect: -3 } result
                && result.WeaponExplodes == (result.Effect <= -3)
                && result.WeaponExplodes
                && dangerous.Ready
                && Shot("Very Dangerous", 12).Outcome is { WeaponExplodes: false }
                && Shot("Auto 2", 3).Outcome is { ExplodesAtEffect: null, WeaponExplodes: false },
            "Attack resolution reports an exploding weapon and can still be confirmed"
        );
        var saved = JsonSerializer.Deserialize<AttackOutcome>(
            JsonSerializer.Serialize(dangerous.Outcome)
        )!;
        var legacy = JsonSerializer.Deserialize<AttackOutcome>(
            """{"AttackRoll":3,"Modifier":-2,"DamageRoll":null,"OverallProtection":0,"ArmourPiercing":0}"""
        )!;
        Check(
            saved.WeaponExplodes && saved.AttackSummary == dangerous.Outcome!.AttackSummary,
            "An exploded weapon survives saving the encounter"
        );
        Check(
            legacy is { WeaponExplodes: false, ExplodesAtEffect: null },
            "An attack saved before exploding weapons still loads"
        );

        Console.WriteLine(
            "Weapon traits: Bulky, Very Bulky, Smart, Smasher, Dangerous and Very Dangerous passed."
        );
    }
}
