using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

public static class CharacterSheetChecks
{
    // A campaign file from before PSI gains the column, with no PSI for its characters.
    private static void PsiMigration(string path)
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
            "SELECT COUNT(*) FROM pragma_table_info('Characters') WHERE name = 'Psi'";
        const string before = "20261207010000_CareerGraduationAndDirectEntry";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
        {
            db.GetService<IMigrator>().Migrate(before);
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
        Check(Scalar(column) == 0, "The older schema has no PSI column");
        Scalar(
            """
            INSERT INTO Campaigns (Id, Name, Day, Year, IsActive) VALUES (1, 'Old', 1, 1105, 1);
            INSERT INTO Characters (Id, Description, IsNpc, CampaignId, PlayerName, Name, Race,
                Upp, VisualDistance, Inactive)
            VALUES (1, '', 0, 1, '', 'Before', '', '7777779', 0, 0);
            SELECT 0;
            """
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate();
        Check(
            Scalar(column) == 1
                && Scalar(
                    "SELECT COUNT(*) FROM Characters WHERE Name = 'Before' AND Psi IS NULL AND Upp = '7777779'"
                ) == 1,
            "The migration adds PSI with nothing recorded and leaves the UPP as it was"
        );
        Scalar("UPDATE Characters SET Psi = 9; SELECT 0;");
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate(before);
        Check(
            Scalar(column) == 0
                && Scalar("SELECT COUNT(*) FROM Characters WHERE Name = 'Before'") == 1,
            "Rolling back drops PSI and keeps the character"
        );
    }

    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        // The current value shown on a characteristic card.
        var none = CurrentCharacteristics.None;
        Check(
            none.Value(0, 7) == 7 && none.Value(2, 9) == 9,
            "With no damage recorded, STR, DEX and END are at their scores"
        );
        Check(
            none.Value(3, 8) is null && none.Value(0, null) is null,
            "INT, EDU, SOC and unknown scores have no current value"
        );
        var hurt = new CurrentCharacteristics(1, new CombatHealth(5, 9, 0));
        Check(
            hurt.Value(0, 7) == 5 && hurt.Value(1, 9) == 9 && hurt.Value(2, 8) == 0,
            "Recorded damage gives the current STR, DEX and END"
        );
        Check(
            new CurrentCharacteristics(2, null).Value(0, 7) is null,
            "A character on the map more than once has no single current value"
        );

        // The summaries at the top of the Augments, Armour and Weapons tabs.
        static Augment Aug(AugmentType type, string target, int dm) =>
            new(0, 1, "Check", type, target, dm);
        Check(
            CharacterSheetSummary.Augments([
                Aug(AugmentType.Initiative, "", 1),
                Aug(AugmentType.Attribute, "INT", 1),
            ]) == "INT +1 / Initiative +1",
            "The Augments summary lists attributes before Initiative"
        );
        Check(
            CharacterSheetSummary.Augments([
                Aug(AugmentType.Protection, "", 3),
                Aug(AugmentType.Combat, "", -1),
                Aug(AugmentType.Skill, "Stealth", 1),
                Aug(AugmentType.Skill, "Gun Combat (Slug)", 1),
                Aug(AugmentType.Skill, "gun combat (slug)", 1),
                Aug(AugmentType.Attribute, "PSI", 2),
                Aug(AugmentType.Attribute, "STR", 2),
                Aug(AugmentType.Attribute, "STR", 1),
                Aug(AugmentType.Attribute, "DEX", 2),
                Aug(AugmentType.Attribute, "DEX", -2),
                Aug(AugmentType.Protection, "", 2),
            ]) == "STR +3 / PSI +2 / Gun Combat (Slug) +2 / Stealth +1 / Attacks -1 / DR +5",
            "The Augments summary totals each target, in a fixed order, and leaves out a total of zero"
        );
        Check(
            CharacterSheetSummary.Augments(null) == ""
                && CharacterSheetSummary.Augments([Aug(AugmentType.Attribute, "STR", 0)]) == "",
            "With nothing to add up the Augments summary is empty"
        );
        static CharacterEquipmentDetails Carried(
            bool equipped,
            EquipmentKind kind,
            string name,
            Action<EquipmentItem>? set = null
        )
        {
            var item = new EquipmentItem { Kind = kind, Name = name };
            set?.Invoke(item);
            return new() { Equipped = equipped, Equipment = item };
        }
        CharacterEquipmentDetails[] carried =
        [
            Carried(
                true,
                EquipmentKind.Armour,
                "Combat Armour",
                a =>
                {
                    a.Protection = 13;
                    a.ProtectionL = 6;
                    a.ProtectionE = 8;
                }
            ),
            Carried(
                true,
                EquipmentKind.Armour,
                "Reflec",
                a =>
                {
                    a.Protection = 4;
                    a.ProtectionL = 4;
                }
            ),
            Carried(
                false,
                EquipmentKind.Armour,
                "Battle Dress",
                a =>
                {
                    a.Protection = 25;
                    a.ProtectionK = 9;
                }
            ),
            Carried(
                false,
                EquipmentKind.Weapon,
                "Laser Rifle",
                w =>
                {
                    w.Range = 200;
                    w.Damage = "5D";
                }
            ),
            Carried(true, EquipmentKind.Weapon, "Stunstick", w => w.Damage = "2D"),
            Carried(
                true,
                EquipmentKind.Weapon,
                "Gauss Pistol",
                w =>
                {
                    w.Range = 30;
                    w.Damage = "3D";
                }
            ),
            Carried(true, EquipmentKind.Weapon, "Broadsword", w => w.Damage = "4D"),
            Carried(
                true,
                EquipmentKind.Weapon,
                "Gauss Rifle",
                w =>
                {
                    w.Range = 600;
                    w.Damage = "4D";
                }
            ),
        ];
        Check(
            CharacterSheetSummary.ArmourProtection(carried) == 17
                && CharacterSheetSummary.Armour(carried) == "DR +17 / +10 vs Lasers / +8 vs Energy",
            "The Armour summary adds up the worn armour only, with each damage-specific value it has"
        );
        Check(
            CharacterSheetSummary.Weapons(carried)
                == "Gauss Rifle / 600m 4D / Broadsword / Melee 4D"
                && CharacterSheetSummary.Weapons(carried.Take(6))
                    == "Gauss Pistol / 30m 3D / Stunstick / Melee 2D"
                && new CombatLoadout(carried) is { } loadout
                && loadout.RangedWeapon!.Equipment.Name == "Gauss Rifle"
                && loadout.MeleeWeapon.Equipment.Name == "Broadsword",
            "The Weapons summary gives the strongest equipped ranged weapon, then the strongest equipped melee weapon, as the Combat Tracker picks them"
        );
        Check(
            CharacterSheetSummary.Weapons(carried.Skip(7)) == "Gauss Rifle / 600m 4D"
                && CharacterSheetSummary.Weapons([carried[4]]) == "Stunstick / Melee 2D",
            "The Weapons summary shows one weapon when only one kind is equipped"
        );
        Check(
            CharacterSheetSummary.ArmourProtection(carried.Skip(2)) == 0
                && CharacterSheetSummary.Armour(carried.Skip(2)) == ""
                && CharacterSheetSummary.Weapons(carried.Take(4)) == ""
                && CharacterSheetSummary.Armour(null) == ""
                && CharacterSheetSummary.Weapons(null) == "",
            "With nothing worn or equipped the Armour and Weapons summaries are empty"
        );

        await using var data = await TestData.CreateAsync("Home", "Away");
        var db = data.Campaign(1);
        var characters = data.Get<CharacterService>();
        var npcs = data.Get<NpcService>();
        var scenes = data.Get<SceneService>();

        // Record counts for the tab badges.
        var scout = await characters.SaveAsync(
            new Character(0, 1, "Player", "Scout", "", "7A8B96")
        );
        Check(
            await characters.RecordCountsAsync(1, scout) == new CharacterRecordCounts(0, 0, 0, 0),
            "A new Traveller has no records"
        );
        var vest = new EquipmentItem { Kind = EquipmentKind.Armour, Name = "Sheet check vest" };
        var pistol = new EquipmentItem { Kind = EquipmentKind.Weapon, Name = "Sheet check pistol" };
        var knife = new EquipmentItem { Kind = EquipmentKind.Weapon, Name = "Sheet check knife" };
        data.Core.Equipment.AddRange(vest, pistol, knife);
        await data.Core.SaveChangesAsync();
        db.CareerTerms.AddRange(
            new CareerTermEntity
            {
                CharacterId = scout,
                Sequence = 1,
                Service = "Scouts",
            },
            new CareerTermEntity
            {
                CharacterId = scout,
                Sequence = 2,
                Service = "Scouts",
            }
        );
        db.CharacterSkills.AddRange(
            new CharacterSkillEntity
            {
                CharacterId = scout,
                Name = "Pilot (Small Craft)",
                Level = 1,
            },
            new CharacterSkillEntity
            {
                CharacterId = scout,
                Name = "Recon",
                Level = 1,
            },
            new CharacterSkillEntity
            {
                CharacterId = scout,
                Name = "Survival",
                Level = 0,
            }
        );
        db.CharacterEquipment.AddRange(
            new CharacterEquipmentEntity { CharacterId = scout, EquipmentId = vest.Id },
            new CharacterEquipmentEntity { CharacterId = scout, EquipmentId = pistol.Id },
            new CharacterEquipmentEntity { CharacterId = scout, EquipmentId = knife.Id }
        );
        await db.SaveChangesAsync();
        Check(
            await characters.RecordCountsAsync(1, scout) == new CharacterRecordCounts(2, 3, 1, 2),
            "Career terms, skills, armour and weapons are counted"
        );
        Check(
            await characters.RecordCountsAsync(2, scout) == new CharacterRecordCounts(0, 0, 0, 0),
            "Counting another campaign's character gives nothing"
        );

        // PSI: optional, 0 to 33, and stored apart from the UPP.
        async Task<bool> Rejects(Func<Task> save)
        {
            try
            {
                await save();
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        }
        Check(
            (await characters.ListAsync(1)).Single(t => t.Id == scout)
                is { Psi: null, Upp: "7A8B96" },
            "A Traveller has no PSI unless one is recorded"
        );
        var psion = await characters.SaveAsync(
            new Character(0, 1, "Player", "Psion", "", "777777", Psi: 0)
        );
        Check(
            (await characters.ListAsync(1)).Single(t => t.Id == psion) is { Psi: 0, Upp: "777777" },
            "PSI 0 is recorded, is not the same as no PSI, and is not added to the UPP"
        );
        var saved = (await characters.ListAsync(1)).Single(t => t.Id == psion);
        await characters.SaveAsync(saved with { Psi = 33 });
        Check(
            (await characters.ListAsync(1)).Single(t => t.Id == psion).Psi == 33,
            "PSI can be changed, up to 33"
        );
        await characters.SaveAsync(saved with { Psi = null });
        Check(
            (await characters.ListAsync(1)).Single(t => t.Id == psion).Psi is null,
            "PSI can be cleared again"
        );
        Check(
            await Rejects(() => characters.SaveAsync(saved with { Psi = -1 }))
                && await Rejects(() => characters.SaveAsync(saved with { Psi = 34 })),
            "A Traveller's PSI outside 0 to 33 is rejected"
        );
        var psiNpc = await npcs.SaveAsync(
            new Npc(new Character(0, 1, "", "Psi NPC", "", "777777", IsNpc: true, Psi: 11))
        );
        Check(
            (await npcs.ListAsync(1)).Single(n => n.Character.Id == psiNpc).Character
                is { Psi: 11, Upp: "777777" },
            "An NPC's PSI is saved apart from its UPP"
        );
        Check(
            await Rejects(() =>
                npcs.SaveAsync(
                    new Npc(new Character(0, 1, "", "Bad PSI", "", "777777", IsNpc: true, Psi: 34))
                )
            ),
            "An NPC's PSI outside 0 to 33 is rejected"
        );
        Check(
            (await characters.ListAsync(2)).All(t => t.Id != psion),
            "PSI stays with its campaign's characters"
        );
        await characters.DeleteAsync(1, psion);
        await npcs.DeleteAsync(1, psiNpc);
        PsiMigration(Path.Combine(data.DataDirectory, "elsewhere", "psi.dat"));

        // Current STR, DEX and END from the Combat Tracker.
        var scene = await scenes.SaveAsync(
            new SceneInput
            {
                CampaignId = 1,
                Name = "Sheet",
                GridSize = 100,
            },
            SceneImageChecks.Png(200, 200)
        );
        Check(
            await scenes.CurrentCharacteristicsAsync(1, scout) == CurrentCharacteristics.None,
            "A Traveller who is in no scene has no recorded damage"
        );
        await scenes.MoveTravellersHereAsync(1, scene.Id);
        var token = (await scenes.CombatantsAsync(1, scene.Id)).Single(c => c.CharacterId == scout);
        Check(
            await scenes.CurrentCharacteristicsAsync(1, scout) is { Instances: 1, Health: null },
            "A Traveller who has not been hurt is at full"
        );
        async Task SetState(EncounterSnapshot state)
        {
            var json = JsonSerializer.Serialize(state);
            using (db.Write())
                await db
                    .Scenes.Where(s => s.Id == scene.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.EncounterState, json));
        }
        await SetState(
            new EncounterSnapshot(
                false,
                0,
                null,
                0,
                [],
                null,
                [],
                new Dictionary<int, CombatHealth> { [token.Id] = new(7, 4, 0) }
            )
        );
        var current = await scenes.CurrentCharacteristicsAsync(1, scout);
        Check(
            current.Value(0, 7) == 7 && current.Value(1, 10) == 4 && current.Value(2, 8) == 0,
            "Damage saved by the Combat Tracker gives the current values"
        );
        Check(
            await scenes.CurrentCharacteristicsAsync(2, scout) == CurrentCharacteristics.None,
            "Current values respect campaigns"
        );
        // An older scene with only a hit point total: END goes first, as in the Combat Tracker.
        await SetState(new EncounterSnapshot(false, 0, null, 0, [], new() { [token.Id] = 20 }, []));
        current = await scenes.CurrentCharacteristicsAsync(1, scout);
        Check(
            current.Value(0, 7) == 7 && current.Value(1, 10) == 10 && current.Value(2, 8) == 3,
            "A stored hit point total is spread over the characteristics"
        );

        // Patrons and Enemies: no single value when placed more than once.
        var guardId = await npcs.SaveAsync(
            new Npc(new Character(0, 1, "", "Guard", "", "888777"), Type: NpcType.Combatant)
        );
        await scenes.AddNpcInstanceAsync(1, scene.Id, guardId);
        Check(
            await scenes.CurrentCharacteristicsAsync(1, guardId) is { Instances: 1 },
            "One NPC instance has its own current values"
        );
        await scenes.AddNpcInstanceAsync(1, scene.Id, guardId);
        Check(
            await scenes.CurrentCharacteristicsAsync(1, guardId) is { Instances: 2, Health: null },
            "Several NPC instances have no single current value"
        );
        Console.WriteLine(
            "Character sheet tab summaries, record counts, PSI and its migration, current characteristics and campaign isolation passed."
        );
    }
}
