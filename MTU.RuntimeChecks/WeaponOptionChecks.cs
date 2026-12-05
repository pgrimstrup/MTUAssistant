using MTU.Core;

/// <summary>The Accessories and Quality options of a character's weapon.</summary>
public static class WeaponOptionChecks
{
    public static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        // The option lists behind the dialog's two tabs.
        var all = WeaponOptions.All.ToList();
        Check(
            WeaponOptions.Accessories.Count == 10
                && WeaponOptions.Quality.Count == 4
                && all.Select(o => o.Label).Distinct().Count() == all.Count
                && all.All(o => o.Description.Length > 0 && o.Summary.Length > 0),
            "Every accessory and quality option has its own label and a tooltip"
        );
        foreach (var option in all)
        {
            var one = new CharacterEquipmentDetails
            {
                Equipment = new() { Kind = EquipmentKind.Weapon, Range = 10 },
            };
            option.Set(one, true);
            Check(
                option.Get(one) && all.Count(o => o.Get(one)) == 1,
                $"{option.Label} sets its own flag and no other"
            );
        }
        static CharacterEquipmentDetails Weapon(
            Action<CharacterEquipmentDetails>? options = null,
            string traits = "",
            int range = 100,
            string damage = "3D"
        )
        {
            var weapon = new CharacterEquipmentDetails
            {
                Equipped = true,
                Equipment = new()
                {
                    Kind = EquipmentKind.Weapon,
                    Name = range > 0 ? "Rifle" : "Club",
                    Range = range,
                    Damage = damage,
                    Tl = 10,
                    RequiredSkill = range > 0 ? "Gun Combat (Slug)" : "Melee (Bludgeon)",
                    Traits = traits,
                },
            };
            options?.Invoke(weapon);
            return weapon;
        }
        var fitted = Weapon(w => w.Bipod = w.Scope = w.Accurate = w.LongRange = true);
        Check(
            fitted.AttachmentSummary == "Scope, Bipod"
                && fitted.QualitySummary == "Accurate, Long Range"
                && fitted.OptionsSummary == "Scope, Bipod, Accurate, Long Range",
            "The summary lists accessories, then quality"
        );
        var club = Weapon(w => w.Bipod = w.Accurate = w.LongRange = w.Deadly = true, range: 0);
        Check(
            club.OptionsSummary == "Accurate, Deadly"
                && WeaponOptions.Accessories.All(o => !o.Available(club))
                && WeaponOptions
                    .Quality.Where(o => o.Available(club))
                    .Select(o => o.Label)
                    .SequenceEqual(["Accurate", "Deadly", "Improvised"]),
            "A melee weapon takes Accurate, Deadly and Improvised, and no accessories"
        );
        WeaponOptions.ClearUnsupported(club);
        Check(
            club is { Bipod: false, LongRange: false, Accurate: true, Deadly: true },
            "Clearing unticks only what the weapon can't take"
        );
        var armour = new CharacterEquipmentDetails
        {
            Accurate = true,
            Equipment = new() { Kind = EquipmentKind.Armour },
        };
        Check(
            armour.OptionsSummary == "" && all.All(o => !o.Available(armour)),
            "Armour takes no weapon options"
        );

        // In the attack modifiers.
        var skills = new CharacterSkill[]
        {
            new(0, 1, "Gun Combat (Slug)", 1),
            new(0, 1, "Melee (Bludgeon)", 1),
        };
        var shooter = new SceneCombatant(
            1,
            1,
            "Shooter",
            false,
            false,
            true,
            0,
            0,
            "777777",
            Skills: skills
        );
        var target = new SceneCombatant(2, 2, "Target", true, false, true, 1, 0, "777777");
        Encounter Begun(SceneCombatant[] roster, string action, bool aim = false)
        {
            var encounter = new Encounter();
            encounter.Begin(roster, true, true, 0, new Dictionary<int, int> { [1] = 20 }, () => 7);
            encounter.ChooseAction(1, action, roster);
            encounter.SetTarget(1, 2, roster);
            if (aim)
                encounter.ChooseAction(1, "Aim", roster);
            return encounter;
        }
        AttackModifierSummary Modifiers(
            CharacterEquipmentDetails weapon,
            bool aim = false,
            double metres = 1.5
        )
        {
            var roster = new[] { shooter, target with { Column = (int)Math.Round(metres / 1.5) } };
            return AttackModifierCalculator.Calculate(
                Begun(roster, weapon.Equipment.Range > 0 ? "Ranged Attack" : "Melee Attack", aim),
                shooter,
                roster,
                new CombatLoadout([weapon])
            )!;
        }
        static int? Dm(AttackModifierSummary summary, string name) =>
            summary.Rows.FirstOrDefault(r => r.Name == name)?.Dm;

        var plain = Modifiers(Weapon());
        var accurate = Modifiers(Weapon(w => w.Accurate = true));
        var improvised = Modifiers(Weapon(w => w.Improvised = true));
        Check(
            Dm(accurate, "Accurate") == 1
                && accurate.Total == plain.Total + 1
                && Dm(improvised, "Improvised") == -1
                && improvised.Total == plain.Total - 1
                && Dm(plain, "Accurate") is null
                && Dm(plain, "Improvised") is null,
            "Accurate gives DM+1 and Improvised DM-1"
        );
        Check(
            Dm(Modifiers(Weapon(w => w.Accurate = true, range: 0)), "Accurate") == 1
                && Dm(Modifiers(Weapon(w => w.Improvised = true, range: 0)), "Improvised") == -1,
            "Accurate and Improvised apply to melee weapons too"
        );
        Check(
            Dm(Modifiers(Weapon(w => w.Deadly = w.LongRange = true)), "Deadly") is null
                && Modifiers(Weapon(w => w.Deadly = true)).Total == plain.Total,
            "Deadly does not change the attack roll"
        );

        // Laser Sights count on any shot under 50 m, aimed or not.
        var laser = Weapon(w => w.LaserSight = true);
        Check(
            Dm(Modifiers(laser), "Laser Sights") == 1
                && Dm(Modifiers(laser, aim: true), "Laser Sights") == 1
                && Dm(Modifiers(laser, aim: true), "Aim") == 1,
            "Laser Sights give DM+1 whether or not the shot is aimed"
        );

        // Bipod, Gyrostabiliser and the rig against Bulky and Very Bulky (STR 7: -1 and -2).
        int? Bulky(string traits, Action<CharacterEquipmentDetails>? options = null) =>
            Dm(Modifiers(Weapon(options, traits)), traits);
        Check(
            Bulky("Bulky") == -1
                && Bulky("Very Bulky") == -2
                && Bulky("Bulky", w => w.Bipod = true) is null
                && Bulky("Very Bulky", w => w.Bipod = true) is null
                && Bulky("Bulky", w => w.Gyrostabiliser = true) is null
                && Bulky("Very Bulky", w => w.Gyrostabiliser = true) == -2
                && Bulky("Bulky", w => w.GyrostabiliserRig = true) is null
                && Bulky("Very Bulky", w => w.GyrostabiliserRig = true) is null,
            "A Bipod or rig removes Bulky and Very Bulky; a Gyrostabiliser removes Bulky only"
        );

        // Range bands.
        Check(
            new CombatWeaponRange(100, true, 1).Band(399) == "Extreme Range"
                && new CombatWeaponRange(125, true, 1, 400).Band(399) == "Extreme Range"
                && new CombatWeaponRange(125, true, 1, 400).Band(400) == "Out of Range"
                && new CombatWeaponRange(125, true, 1).Band(450) == "Extreme Range"
                && new CombatWeaponRange(125, true, 1, 400).Band(249) == "Long Range",
            "A separate Extreme limit ends Extreme Range there instead of at four times Range"
        );
        var attacking = new CombatantActionState { MajorAction = "Ranged Attack" };
        CombatWeaponRange Range(Action<CharacterEquipmentDetails> options) =>
            new CombatLoadout([Weapon(options)]).RangeFor(attacking)!;
        Check(
            Range(_ => { }) is { Range: 100, ExtremeRange: 0, Scope: false }
                && Range(w => w.ShoulderStock = true) is { Range: 125, ExtremeRange: 400 }
                && Range(w => w.LongRange = true) is { Range: 150, ExtremeRange: 0 }
                && Range(w => w.LongRange = w.ShoulderStock = true)
                    is { Range: 187.5, ExtremeRange: 600 }
                && Range(w => w.HolographicSight = true).Scope,
            "Shoulder Stock, Long Range and Holographic Sights shape the weapon's bands"
        );
        Check(
            Dm(Modifiers(Weapon(), metres: 30), "Short Range") is null
                && Dm(Modifiers(Weapon(w => w.ShoulderStock = true), metres: 30), "Short Range")
                    == 1
                && Dm(Modifiers(Weapon(w => w.ShoulderStock = true), metres: 33), "Short Range")
                    is null
                && Dm(Modifiers(Weapon(w => w.LongRange = true), metres: 36), "Short Range") == 1,
            "Short Range reaches 25% further with a Shoulder Stock and 50% with Long Range"
        );

        // Damage.
        Check(
            WeaponQuality.ImprovisedDamage("3D") == "3D-3"
                && WeaponQuality.ImprovisedDamage("2D+2") == "2D"
                && WeaponQuality.ImprovisedDamage("2d + 3") == "2D+1"
                && WeaponQuality.ImprovisedDamage("4D-2") == "4D-6"
                && WeaponQuality.ImprovisedDamage("D3") == "D3-1"
                && WeaponQuality.ImprovisedDamage("Stun") == "Stun"
                && WeaponQuality.ImprovisedDamage("5") == "5"
                && WeaponQuality.ImprovisedDamage(null) == ""
                && AttackResolution.TryRollDamage("3D-3", _ => 4, out var reduced)
                && reduced == 9,
            "An improvised weapon takes 1 off each damage die"
        );
        var deadly = WeaponQuality.DeadlyDie(sides => sides == 6 ? 1 : 2);
        Check(
            deadly(6) == 3
                && WeaponQuality.DeadlyDie(_ => 2)(6) == 3
                && WeaponQuality.DeadlyDie(_ => 5)(6) == 5
                && WeaponQuality.DeadlyDie(_ => 1)(2) == 2,
            "A Deadly die showing 1 or 2 counts as 3"
        );
        AttackResolution Attack(CharacterEquipmentDetails weapon)
        {
            var roster = new[] { shooter, target };
            return Begun(roster, "Ranged Attack")
                .BeginAttack(1, roster, new CombatLoadout([weapon]), null, 0);
        }
        // Two sixes to hit, then every damage die shows 1.
        static Func<int, int> SixesThenOnes()
        {
            var rolls = 0;
            return _ => rolls++ < 2 ? 6 : 1;
        }
        var makeshift = Weapon(w => w.Improvised = true);
        var makeshiftAttack = Attack(makeshift);
        Check(
            makeshiftAttack.Weapon.Damage == "3D-3"
                && makeshift.Equipment.Damage == "3D"
                && !makeshiftAttack.Deadly,
            "An improvised weapon attacks with the reduced damage, leaving the catalogue item alone"
        );
        var fine = Attack(Weapon(w => w.Deadly = true));
        fine.AutoRoll(SixesThenOnes());
        var ordinary = Attack(Weapon());
        ordinary.AutoRoll(SixesThenOnes());
        Check(
            fine is { Deadly: true, DamageRoll: 9 } && ordinary is { Deadly: false, DamageRoll: 3 },
            "A Deadly weapon's auto-rolled damage dice count 1 as 3"
        );
        fine.SetDamageRoll(4);
        Check(fine.DamageRoll == 4, "A typed damage roll is taken as entered for a Deadly weapon");

        Console.WriteLine(
            "Weapon options: accessories, quality, Bulky relief, Laser Sights, range bands, Improvised and Deadly damage passed."
        );
    }
}
