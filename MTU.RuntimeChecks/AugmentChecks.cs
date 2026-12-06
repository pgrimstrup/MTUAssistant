using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MTU.Core;
using MTU.Core.Data;

/// <summary>Augments: their rules, their effect on attack rolls, Initiative and Tactics, and the
/// service that stores them and moves saved health with an Attribute Augment.</summary>
public static class AugmentChecks
{
    /// <summary>Natural DR becomes a Protection Augment of the same value when a campaign file is
    /// migrated, and comes back on rollback. The old rows are inserted by SQL so later columns
    /// don't break this.</summary>
    private static void NaturalDrMigration(string path)
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        long Scalar(string sql)
        {
            SqliteConnection.ClearAllPools();
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt64(command.ExecuteScalar());
        }
        const string column =
            "SELECT COUNT(*) FROM pragma_table_info('Characters') WHERE name = 'NaturalDr'";
        const string before = "20261206030000_CharacterAugments";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
        {
            db.GetService<IMigrator>().Migrate(before);
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
        Check(Scalar(column) == 1, "The older schema has Natural DR on the character");
        Scalar(
            """
            INSERT INTO Campaigns (Id, Name, Day, Year, IsActive) VALUES (1, 'Old', 1, 1105, 1);
            INSERT INTO Characters (Id, Description, IsNpc, CampaignId, PlayerName, Name, Race,
                Upp, NaturalDr, VisualDistance, Inactive)
            VALUES (1, '', 0, 1, '', 'Tough', '', '777777', 3, 0, 0),
                   (2, '', 1, 1, '', 'Soft', '', '777777', 0, 0, 0);
            INSERT INTO CharacterAugments (CharacterId, Name, Type, Target, Dm, Exceptions)
            VALUES (1, 'Graft', 0, 'STR', 2, 0);
            SELECT 0;
            """
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate();
        Check(
            Scalar(column) == 0
                && Scalar("SELECT COUNT(*) FROM Characters WHERE Name IN ('Tough', 'Soft')") == 2,
            "The Natural DR column is dropped and the characters are kept"
        );
        Check(
            Scalar(
                "SELECT COUNT(*) FROM CharacterAugments WHERE CharacterId = 1 AND Name = 'Natural DR' AND Type = 4 AND Target = '' AND Dm = 3 AND Exceptions = 0"
            ) == 1
                && Scalar("SELECT COUNT(*) FROM CharacterAugments") == 2,
            "A Natural DR above 0 becomes a Protection Augment of the same value, and 0 becomes nothing"
        );
        Scalar(
            "INSERT INTO CharacterAugments (CharacterId, Name, Type, Target, Dm, Exceptions) VALUES (1, 'Scales', 4, '', 2, 0); SELECT 0;"
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate(before);
        Check(
            Scalar("SELECT NaturalDr FROM Characters WHERE Id = 1") == 5
                && Scalar("SELECT NaturalDr FROM Characters WHERE Id = 2") == 0
                && Scalar("SELECT COUNT(*) FROM CharacterAugments WHERE Type = 4") == 0
                && Scalar("SELECT COUNT(*) FROM CharacterAugments WHERE Name = 'Graft'") == 1,
            "Rolling back turns the Protection Augments into Natural DR and keeps the other Augments"
        );
    }

    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        static void RejectRule(Augment augment, string message)
        {
            var rejected = false;
            try
            {
                AugmentRules.Validate(augment);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Check(rejected, message);
        }
        static async Task Reject(Func<Task> operation, string message)
        {
            var rejected = false;
            try
            {
                await operation();
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Check(rejected, message);
        }
        static Augment Attribute(string name, string target, int dm, bool aiming = false) =>
            new(
                0,
                1,
                name,
                AugmentType.Attribute,
                target,
                dm,
                aiming ? AugmentExceptions.Aiming : AugmentExceptions.None
            );
        static Augment Skill(string name, string target, int dm, bool aiming = false) =>
            new(
                0,
                1,
                name,
                AugmentType.Skill,
                target,
                dm,
                aiming ? AugmentExceptions.Aiming : AugmentExceptions.None
            );

        // Validation and tidying.
        Check(
            AugmentRules.Validate(Attribute("  Muscle graft ", "str", 2))
                is { Name: "Muscle graft", Target: "STR", Dm: 2 },
            "An Attribute Augment is trimmed and its attribute written in capitals"
        );
        Check(
            AugmentRules.Validate(Skill("Link", " gun combat (Energy) ", 1)).Target
                == "Gun Combat (Energy)"
                && AugmentRules.Validate(Skill("Link", "science", 1)).Target == "Science"
                && AugmentRules.Validate(Skill("Link", "Zero-G Dance", -1)).Target
                    == "Zero-G Dance",
            "A Skill Augment takes a catalogued skill, with or without a speciality, or a custom one"
        );
        Check(
            AugmentRules
                .Validate(new Augment(0, 1, "Reflexes", AugmentType.Initiative, "DEX", 1))
                .Target == ""
                && AugmentRules
                    .Validate(new Augment(0, 1, "Targeting", AugmentType.Combat, "x", -2))
                    .Target == "",
            "Initiative and Combat DM Augments have no target"
        );
        RejectRule(Attribute(" ", "STR", 1), "An Augment needs a name");
        RejectRule(Attribute("Graft", "LUCK", 1), "An Attribute Augment needs a characteristic");
        // PSI is a target too, though it is not in the UPP.
        Augment[] psionic = [Attribute("Amplifier", "psi", 2), Attribute("Damper", "PSI", -5)];
        Check(
            AugmentRules.Validate(psionic[0]).Target == "PSI"
                && AugmentRules.AttributeTargets.SequenceEqual([
                    "STR",
                    "DEX",
                    "END",
                    "INT",
                    "EDU",
                    "SOC",
                    "PSI",
                ]),
            "PSI can be the attribute of an Attribute Augment"
        );
        Check(
            AugmentRules.PsiBonus(psionic) == -3
                && AugmentRules.PsiBonus([Attribute("Graft", "STR", 2)]) == 0
                && AugmentRules.PsiBonus(null) == 0
                && AugmentRules.EffectivePsi(7, psionic) == 4
                && AugmentRules.EffectivePsi(1, psionic) == 0
                && AugmentRules.EffectivePsi(32, [psionic[0]]) == 33
                && AugmentRules.EffectivePsi(null, psionic) is null,
            "PSI Augments add to a recorded PSI within 0 to 33, and do not give PSI to a character with none"
        );
        Check(
            AugmentRules.AttributeBonus(psionic).SequenceEqual([0, 0, 0, 0, 0, 0])
                && AugmentRules.EffectiveUpp("777777", psionic) == "777777"
                && AugmentRules.EffectiveUpp("7777779", psionic) == "7777779"
                && AugmentRules.MaximumHealth("777777", psionic) == new CombatHealth(7, 7, 7)
                && new Character(0, 1, "", "Psion", "", "777777", Augments: psionic, Psi: 9)
                    is { EffectivePsi: 6, EffectiveUpp: "777777", Psi: 9 },
            "A PSI Augment leaves the UPP, digits after SOC and hit points alone"
        );
        RejectRule(Skill("Link", "", 1), "A Skill Augment needs a skill");
        RejectRule(Attribute("Graft", "STR", AugmentRules.MaximumDm + 1), "The DM has a limit");
        RejectRule(
            Attribute("Graft", "STR", 1) with
            {
                Exceptions = (AugmentExceptions)8,
            },
            "An unknown exception is rejected"
        );
        Check(
            AugmentRules.Validate(Attribute("Graft", "STR", 0)).Dm == 0
                && AugmentRules.Validate(Attribute("Graft", "STR", -3)).Dm == -3,
            "The DM may be zero or negative"
        );

        // Which skills a Skill Augment covers.
        var allGuns = Skill("Smartlink", "Gun Combat", 1);
        var energyOnly = Skill("Coil tuner", "Gun Combat (Energy)", 2);
        Check(
            AugmentRules.AppliesToSkill(allGuns, "Gun Combat (Slug)")
                && AugmentRules.AppliesToSkill(allGuns, "gun combat (energy)")
                && AugmentRules.AppliesToSkill(allGuns, "Gun Combat (Archaic)")
                && AugmentRules.AppliesToSkill(allGuns, "Gun Combat")
                && !AugmentRules.AppliesToSkill(allGuns, "Melee (Blade)"),
            "An Augment for a skill with no speciality covers all its specialities"
        );
        Check(
            AugmentRules.AppliesToSkill(energyOnly, "Gun Combat (Energy)")
                && !AugmentRules.AppliesToSkill(energyOnly, "Gun Combat (Slug)")
                && !AugmentRules.AppliesToSkill(energyOnly, "Gun Combat"),
            "An Augment for a speciality covers that speciality only"
        );
        Check(
            AugmentRules.SkillDm([allGuns, energyOnly], "Gun Combat (Energy)") == 3
                && AugmentRules.SkillDm([allGuns, energyOnly], "Gun Combat (Slug)") == 1
                && AugmentRules.SkillDm([Skill("Library", "Science", 1)], "Science (Physics)") == 1
                && AugmentRules.SkillDm([Attribute("Graft", "STR", 2)], "Gun Combat (Slug)") == 0
                && AugmentRules.SkillDm(null, "Gun Combat (Slug)") == 0,
            "Skill Augments add up, for combat and non-combat skills alike"
        );
        Check(
            AugmentRules.SkillDm([Skill("Link", "Gun Combat", 1, aiming: true)], "Gun Combat", true)
                == 0
                && AugmentRules.SkillDm(
                    [Skill("Link", "Gun Combat", 1, aiming: true)],
                    "Gun Combat",
                    false
                ) == 1,
            "The Aiming exception switches an Augment off only while aiming"
        );

        // Attribute Augments change the scores.
        Augment[] grafts = [Attribute("Graft", "STR", 2), Attribute("Frail", "END", -1)];
        Check(
            AugmentRules.AttributeBonus(grafts).SequenceEqual([2, 0, -1, 0, 0, 0])
                && AugmentRules.EffectiveUpp("777777", grafts) == "976777"
                && AugmentRules.EffectiveUpp("777777A", grafts) == "976777A",
            "Attribute Augments are added to the scores and digits after SOC are kept"
        );
        Check(
            AugmentRules.EffectiveUpp("?17777", [Attribute("Graft", "STR", 2)]) == "?17777"
                && AugmentRules.EffectiveUpp("717777", [Attribute("Clumsy", "DEX", -5)]) == "707777"
                && AugmentRules.EffectiveUpp("Z77777", [Attribute("Graft", "STR", 5)]) == "Z77777"
                && AugmentRules.EffectiveUpp("7a7777", [allGuns]) == "7a7777"
                && AugmentRules.EffectiveUpp(null, grafts) == "",
            "An unrecorded score stays unrecorded, scores stay within 0 to 33, and an unchanged UPP is returned as stored"
        );
        Check(
            AugmentRules.MaximumHealth("777777", grafts) == new CombatHealth(9, 7, 6),
            "Hit points use the augmented STR, DEX and END"
        );
        Check(
            new CombatHealth(5, 7, 0).Shifted(new(2, 0, 3), new(9, 7, 10))
                == new CombatHealth(7, 7, 3)
                && new CombatHealth(1, 7, 0).Shifted(new(-2, 0, 0), new(5, 7, 7))
                    == new CombatHealth(0, 7, 0)
                && new CombatHealth(0, 0, 0).Shifted(new(2, 0, 0), new(9, 7, 7))
                    == new CombatHealth(0, 0, 0),
            "Saved health moves with its maximum, stays within it, and the dead stay dead"
        );

        // Attack rolls.
        static CharacterEquipmentDetails Weapon(string name, double range, string skill) =>
            new()
            {
                Equipped = true,
                Equipment = new()
                {
                    Kind = EquipmentKind.Weapon,
                    Name = name,
                    Damage = "3D",
                    Range = range,
                    RequiredSkill = skill,
                },
            };
        var loadout = new CombatLoadout([
            Weapon("Laser Rifle", 100, "Gun Combat (Energy)"),
            Weapon("Club", 0, "Melee (Bludgeon)"),
        ]);
        Augment[] fitted =
        [
            Skill("Smartlink", "Gun Combat", 1, aiming: true),
            Skill("Blade arm", "Melee (Blade)", 4),
            new(0, 1, "Combat drug", AugmentType.Combat, "", 2),
            new(0, 1, "Reflex booster", AugmentType.Initiative, "", 3),
            // Already part of the UPP below: DEX 9 is 12 with it.
            Attribute("Nerve splice", "DEX", 3, aiming: true),
        ];
        var actor = new SceneCombatant(
            1,
            1,
            "Hero",
            false,
            false,
            true,
            0,
            0,
            "7C7777",
            Skills: [new(0, 1, "Gun Combat (Energy)", 1), new(0, 1, "Melee (Bludgeon)", 1)],
            Augments: fitted
        );
        var target = new SceneCombatant(2, 2, "Foe", true, false, true, 1, 0, "777777");
        var roster = new[] { actor, target };
        var encounter = new Encounter();
        encounter.Begin(roster, true, true, 0, new Dictionary<int, int> { [1] = 2 }, () => 7);
        Check(
            encounter.Initiative[1] == 5 && encounter.Initiative[2] == -1,
            "An Initiative Augment is added to a Traveller's typed-in Effect"
        );
        encounter.SelectCombatant(1, roster);
        encounter.ChooseAction(1, "Ranged Attack", roster, 2);
        encounter.SetTarget(1, 2, roster);
        var ranged = AttackModifierCalculator.Calculate(encounter, actor, roster, loadout)!;
        Check(
            ranged.Rows.Any(r => r is { Name: "Augment: Smartlink", Dm: 1 })
                && ranged.Rows.Any(r => r is { Name: "Augment: Combat drug", Dm: 2 })
                && ranged.Rows.Any(r => r is { Name: "DEX", Dm: 2 })
                && ranged.Rows.Count(r => r.Name.StartsWith("Augment:")) == 2,
            "A ranged attack gets the Skill Augment for its weapon and the Combat DM Augment, each as a row"
        );
        encounter.ResetActions(1, roster);
        encounter.ChooseAction(1, "Aim", roster);
        encounter.ChooseAction(1, "Ranged Attack", roster, 2);
        encounter.SetTarget(1, 2, roster);
        var aimed = AttackModifierCalculator.Calculate(encounter, actor, roster, loadout)!;
        Check(
            aimed.Rows.Any(r => r is { Name: "Aim", Dm: 1 })
                && aimed.Rows.Any(r =>
                    r is { Name: "Augment: Smartlink (not while aiming)", Dm: 0 }
                )
                && aimed.Rows.Any(r =>
                    r is { Name: "Augment: Nerve splice (not while aiming)", Dm: 0 }
                )
                && aimed.Rows.Any(r => r is { Name: "DEX", Dm: 1 })
                && aimed.Rows.Any(r => r is { Name: "Augment: Combat drug", Dm: 2 })
                && aimed.Total == ranged.Total - 1,
            "With an Aim bonus, Augments excepted for Aiming give nothing: the skill DM goes and DEX loses its Augment"
        );
        encounter.ResetActions(1, roster);
        encounter.ChooseAction(1, "Melee Attack", roster, 2);
        encounter.SetTarget(1, 2, roster);
        var melee = AttackModifierCalculator.Calculate(encounter, actor, roster, loadout)!;
        Check(
            melee.Rows.Any(r => r is { Name: "Augment: Combat drug", Dm: 2 })
                && melee.Rows.Count(r => r.Name.StartsWith("Augment:")) == 1
                && melee.Rows.Any(r => r is { Name: "DEX", Dm: 2 }),
            "A melee attack gets the Combat DM Augment, not Augments for other skills or specialities"
        );
        var plain = AttackModifierCalculator.Calculate(
            encounter,
            actor with
            {
                Augments = null,
            },
            roster,
            loadout
        )!;
        Check(
            !plain.Rows.Any(r => r.Name.StartsWith("Augment:")) && plain.Total == melee.Total - 2,
            "A combatant with no Augments gets no Augment rows"
        );

        // Protection: armour that stacks with worn armour and other Protection Augments.
        Check(
            AugmentRules.Validate(
                new Augment(
                    0,
                    1,
                    "Subdermal armour",
                    AugmentType.Protection,
                    "STR",
                    2,
                    AugmentExceptions.Aiming
                )
            )
                is { Target: "", Dm: 2, Exceptions: AugmentExceptions.None },
            "A Protection Augment has no target and no exception"
        );
        RejectRule(
            new Augment(0, 1, "Thin skin", AugmentType.Protection, "", -1),
            "Protection cannot be negative"
        );
        Check(
            AugmentRules.TypeLabel(AugmentType.Protection) == "Protection"
                && AugmentRules.AppliesTo(new Augment(0, 1, "Hide", AugmentType.Protection, "", 1))
                    == "Armour",
            "A Protection Augment is labelled as armour"
        );
        var vest = new CharacterEquipmentDetails
        {
            Equipped = true,
            Equipment = new()
            {
                Kind = EquipmentKind.Armour,
                Name = "Vest",
                Protection = 4,
            },
        };
        var armoured = target with
        {
            Augments =
            [
                new(0, 2, "Subdermal armour", AugmentType.Protection, "", 2),
                new(0, 2, "Scales", AugmentType.Protection, "", 3),
                new(0, 2, "Nothing", AugmentType.Protection, "", 0),
                new(0, 2, "Combat drug", AugmentType.Combat, "", 2),
            ],
        };
        var shielded = encounter.BeginAttack(
            1,
            [actor, armoured],
            loadout,
            new CombatLoadout([vest])
        );
        Check(
            shielded.OverallProtection == 9
                && shielded.ProtectionBreakdown == "DR +4, DR +2 Subdermal armour, DR +3 Scales",
            "Protection Augments stack with worn armour and each other, each listed by name"
        );
        Check(
            encounter.BeginAttack(1, [actor, armoured], loadout, null).OverallProtection == 5
                && encounter.BeginAttack(1, roster, loadout, null).OverallProtection == 0,
            "Protection Augments protect without armour, and a target without them has none"
        );

        // Initiative and Tactics for the GM's side.
        var officer = new SceneCombatant(
            3,
            3,
            "Officer",
            true,
            false,
            true,
            2,
            0,
            "777777",
            MilitaryTactics: 1,
            Tactics: 0,
            Augments:
            [
                new(0, 3, "Reflex booster", AugmentType.Initiative, "", 2),
                Skill("Battle computer", "Tactics", 2),
            ]
        );
        var plainOfficer = officer with { Augments = null };
        var enemies = new Encounter();
        enemies.Begin([officer], true, true, 0, new Dictionary<int, int>(), () => 7);
        var unaugmented = new Encounter();
        unaugmented.Begin([plainOfficer], true, true, 0, new Dictionary<int, int>(), () => 7);
        Check(
            unaugmented.EnemyTactics == 0
                && enemies.EnemyTactics == 2
                && enemies.Initiative[3] == unaugmented.Initiative[3] + 2 + 2,
            "An NPC's Initiative Augment is added to its initiative, and a Tactics Augment to its side's Tactics check"
        );
        Check(
            Encounter.RollTravellers([actor], true, () => 7).Initiative[1] == 1
                && Encounter.InitiativeAugmentDm(actor) == 3,
            "Auto-rolled Traveller initiative leaves the Augment out, since Begin adds it"
        );
        var joining = new Encounter();
        joining.Begin([target], true, true, 0, new Dictionary<int, int>(), () => 7);
        joining.AddCombatant(officer, [target, officer], () => 7);
        Check(
            joining.Initiative[3] == unaugmented.Initiative[3] + 2,
            "An NPC joining an encounter gets its Initiative Augment"
        );

        // The service: storage, campaign isolation and saved health.
        await using var data = await TestData.CreateAsync("Home", "Away");
        var characters = data.Get<CharacterService>();
        var augments = data.Get<AugmentService>();
        var scenes = data.Get<SceneService>();
        var scout = await characters.SaveAsync(
            new Character(0, 1, "Player", "Scout", "", "777777")
        );
        var graft = await augments.SaveAsync(
            1,
            Attribute("Graft", "str", 2) with
            {
                CharacterId = scout,
            }
        );
        var link = await augments.SaveAsync(
            1,
            Skill("Smartlink", "gun combat", 1, aiming: true) with
            {
                CharacterId = scout,
            }
        );
        var saved = await augments.ListAsync(1, scout);
        Check(
            saved.Count == 2
                && saved[0] is { Name: "Graft", Type: AugmentType.Attribute, Target: "STR", Dm: 2 }
                && saved[1]
                    is {
                        Name: "Smartlink",
                        Type: AugmentType.Skill,
                        Target: "Gun Combat",
                        Exceptions: AugmentExceptions.Aiming
                    }
                && saved[0].Id == graft
                && saved[1].Id == link,
            "Augments are saved and listed by name"
        );
        Check(
            (await characters.RecordCountsAsync(1, scout)).Augments == 2,
            "Augments are counted for the tab badge"
        );
        Check(
            (await augments.ListAsync(2, scout)).Count == 0,
            "Another campaign sees none of the Augments"
        );
        await Reject(
            () => augments.SaveAsync(2, Attribute("Graft", "STR", 1) with { CharacterId = scout }),
            "An Augment cannot be added through another campaign"
        );
        await Reject(
            () =>
                augments.SaveAsync(
                    1,
                    Attribute("Graft", "STR", 1) with
                    {
                        Id = graft,
                        CharacterId = scout + 100,
                    }
                ),
            "An Augment cannot be moved to a character that is not in the campaign"
        );
        await augments.DeleteAsync(2, scout, graft);
        Check(
            (await augments.ListAsync(1, scout)).Count == 2,
            "An Augment cannot be removed through another campaign"
        );

        var scene = await scenes.SaveAsync(
            new SceneInput
            {
                CampaignId = 1,
                Name = "Augments",
                GridSize = 100,
            },
            SceneImageChecks.Png(200, 200)
        );
        await scenes.MoveTravellersHereAsync(1, scene.Id);
        var token = (await scenes.CombatantsAsync(1, scene.Id)).Single(c => c.CharacterId == scout);
        Check(
            token.Upp == "977777"
                && Encounter.MaximumHp(token) == 23
                && token.Augments is { Count: 2 },
            "The Combat Tracker gets the augmented UPP, hit points and the Augments"
        );
        Check(
            (await scenes.DescribeCombatantAsync(1, scene.Id, token.Id)).Attributes.Any(a =>
                a is { Label: "STR", Value: "9" }
            ),
            "Describe shows the augmented characteristics"
        );
        // Wounded: STR 5 of 9, END 0 of 7.
        var open = new Encounter();
        open.Restore(
            new EncounterSnapshot(
                false,
                0,
                null,
                0,
                [],
                null,
                [],
                new Dictionary<int, CombatHealth> { [token.Id] = new(5, 7, 0) }
            ),
            [token]
        );
        await scenes.SaveEncounterAsync(1, scene.Id, open.Snapshot());
        var endurance = await augments.SaveAsync(
            1,
            Attribute("Second heart", "END", 3) with
            {
                CharacterId = scout,
            }
        );
        Check(
            (await scenes.LoadEncounterAsync(1, scene.Id))!.Attributes![token.Id]
                is { Strength: 5, Dexterity: 7, Endurance: 3 },
            "Adding an Attribute Augment raises the saved health by the same amount"
        );
        await augments.SaveAsync(
            1,
            new Augment(endurance, scout, "Second heart", AugmentType.Attribute, "END", 1)
        );
        Check(
            (await scenes.LoadEncounterAsync(1, scene.Id))!.Attributes![token.Id]
                is { Strength: 5, Endurance: 1 },
            "Changing an Augment's DM moves the saved health by the difference"
        );
        await augments.DeleteAsync(1, scout, graft);
        var afterRemoval = await scenes.LoadEncounterAsync(1, scene.Id);
        Check(
            afterRemoval!.Attributes![token.Id] is { Strength: 3, Dexterity: 7, Endurance: 1 },
            "Removing an Attribute Augment takes its effect back out of the saved health"
        );
        token = (await scenes.CombatantsAsync(1, scene.Id)).Single(c => c.CharacterId == scout);
        Check(
            token.Upp == "778777" && Encounter.MaximumHp(token) == 22,
            "The Combat Tracker follows the Augments as they change"
        );
        // The open Battlemap still holds the health from before the change.
        open.ReloadHealth(afterRemoval, [token.Id]);
        Check(
            open.Health(token) is { Strength: 3, Dexterity: 7, Endurance: 1 },
            "An open encounter takes the moved health instead of writing the old values back"
        );
        var current = await scenes.CurrentCharacteristicsAsync(1, scout);
        Check(
            current.Value(0, 7) == 3 && current.Value(2, 8) == 1,
            "The character sheet shows the moved current values"
        );
        await augments.SaveAsync(
            1,
            new Augment(link, scout, "Smartlink", AugmentType.Skill, "Gun Combat", 2)
        );
        Check(
            (await scenes.LoadEncounterAsync(1, scene.Id))!.Attributes![token.Id]
                is { Strength: 3, Endurance: 1 },
            "A Skill Augment leaves saved health alone"
        );
        // Trading, Steward and mail DMs, and the UPP shown in the tables.
        var listed = (await characters.ListAsync(1)).Single(c => c.Id == scout);
        Check(
            listed is { Upp: "777777", EffectiveUpp: "778777", Augments.Count: 2 }
                && CharacterService.TradingModifier([listed], "Broker") == -3
                && await characters.MailModifiersAsync(1) == (0, 0),
            "A listed character keeps its stored UPP beside the augmented one"
        );
        await augments.SaveAsync(1, Attribute("Wafer jack", "INT", 3) with { CharacterId = scout });
        await augments.SaveAsync(
            1,
            Attribute("Noble bearing", "SOC", 5) with
            {
                CharacterId = scout,
            }
        );
        listed = (await characters.ListAsync(1)).Single(c => c.Id == scout);
        Check(
            listed is { Upp: "777777", EffectiveUpp: "778A7C" }
                && CharacterService.TradingModifier([listed], "Broker") == -2
                && CharacterService.TradingModifier([listed], "Streetwise") == -2,
            "Trading DMs use INT and EDU with their Attribute Augments"
        );
        Check(
            (await characters.StewardModifierAsync(1)).Value == -2
                && await characters.MailModifiersAsync(1) == (0, 2),
            "The Steward DM and the mail SOC DM use the augmented scores"
        );
        await augments.SaveAsync(1, Skill("Market feed", "Broker", 2) with { CharacterId = scout });
        await augments.SaveAsync(
            1,
            Skill("Etiquette chip", "Steward", 1) with
            {
                CharacterId = scout,
            }
        );
        listed = (await characters.ListAsync(1)).Single(c => c.Id == scout);
        Check(
            CharacterService.TradingModifier([listed], "Broker") == 0
                && CharacterService.TradingModifier([listed], "Streetwise") == -2
                && (await characters.StewardModifierAsync(1)) is { Value: -1, HasSkill: false }
                && CharacterService.SkillDm(listed, "Broker") == -3,
            "Trading and Steward DMs add the Skill Augments for their own skill, without counting as training"
        );
        var agent = await data.Get<NpcService>()
            .SaveAsync(new Npc(new Character(0, 1, "", "Agent", "", "888888")));
        await augments.SaveAsync(1, Attribute("Graft", "DEX", -2) with { CharacterId = agent });
        Check(
            (await data.Get<NpcService>().ListAsync(1)).Single().Character
                is { Upp: "888888", EffectiveUpp: "868888" },
            "A listed NPC has its augmented UPP too"
        );
        await characters.DeleteAsync(1, scout);
        Check(
            !await data.Campaign(1).CharacterAugments.AnyAsync(a => a.CharacterId == scout),
            "Augments are deleted with their character"
        );
        NaturalDrMigration(Path.Combine(data.DataDirectory, "elsewhere", "natural-dr.dat"));
        Console.WriteLine(
            "Augment rules, attack, Initiative and Tactics DMs, Protection, the Natural DR migration, storage, campaign isolation and saved health passed."
        );
    }
}
