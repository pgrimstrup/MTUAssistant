using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MTU.Core;
using MTU.Core.Data;

public static class WeaponSkillChecks
{
    /// <summary>Dropping the Targeting System, FOF and Ballistic Tracking Lenses columns keeps
    /// the rest of each row. The old row is inserted by SQL so later columns don't break this.</summary>
    private static void DroppedOptionColumns(string path)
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
        const string columns =
            "SELECT COUNT(*) FROM pragma_table_info('CharacterEquipment') WHERE name IN ('TargetingSystem', 'Fof', 'BallisticTrackingLenses')";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
        {
            db.GetService<IMigrator>().Migrate("20261206010000_WeaponAccessoriesAndQuality");
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
        Check(Scalar(columns) == 3, "The older schema has the three option columns");
        Scalar(
            """
            INSERT INTO Campaigns (Id, Name, Day, Year, IsActive) VALUES (1, 'Old', 1, 1105, 1);
            INSERT INTO Characters (Id, Description, IsNpc, CampaignId, PlayerName, Name, Race,
                Upp, NaturalDr, VisualDistance, Inactive)
            VALUES (1, '', 0, 1, '', 'Traveller', '', '777777', 0, 0, 0);
            INSERT INTO CharacterEquipment (CharacterId, EquipmentId, XRayOutliningAid, Equipped,
                Quantity, Scope, TargetingSystem, LaserSight, HolographicSight, Fof, Phud,
                SmartTracker, BallisticTrackingLenses, Bipod, Accurate)
            VALUES (1, 7, 1, 1, 4, 1, 1, 0, 1, 1, 0, 1, 1, 1, 1);
            SELECT 0;
            """
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate();
        Check(Scalar(columns) == 0, "The three unused option columns are dropped");
        Check(
            Scalar(
                """
                SELECT COUNT(*) FROM CharacterEquipment WHERE CharacterId = 1 AND EquipmentId = 7
                    AND XRayOutliningAid = 1 AND Equipped = 1 AND Quantity = 4 AND Scope = 1
                    AND LaserSight = 0 AND HolographicSight = 1 AND Phud = 0 AND SmartTracker = 1
                    AND Bipod = 1 AND Accurate = 1 AND Deadly = 0
                """
            ) == 1,
            "Dropping the unused option columns keeps the rest of the row"
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate("20261206010000_WeaponAccessoriesAndQuality");
        Check(
            Scalar(columns) == 3
                && Scalar(
                    "SELECT COUNT(*) FROM CharacterEquipment WHERE Quantity = 4 AND Bipod = 1 AND TargetingSystem = 0 AND Fof = 0 AND BallisticTrackingLenses = 0"
                ) == 1,
            "Rolling back brings the three columns back unticked"
        );
    }

    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        await using var data = await TestData.CreateAsync("Weapon skills");
        var campaign = data.Campaign(1);
        var db = data.Core;
        campaign.Characters.Add(
            new CharacterEntity
            {
                Id = 1,
                CampaignId = 1,
                Name = "Traveller",
            }
        );
        await campaign.SaveChangesAsync();
        db.Equipment.AddRange(
            new EquipmentItem
            {
                Id = 1,
                Name = "Existing rifle",
                Kind = EquipmentKind.Weapon,
                RequiredSkill = "",
                Range = 100,
            },
            new EquipmentItem
            {
                Id = 2,
                Name = "Existing suit",
                Kind = EquipmentKind.Armour,
                RequiredSkill = "Vacc Suit 1",
            }
        );
        await db.SaveChangesAsync();
        campaign.CharacterEquipment.Add(
            new CharacterEquipmentEntity
            {
                CharacterId = 1,
                EquipmentId = 1,
                Equipped = true,
            }
        );
        await campaign.SaveChangesAsync();
        Check(
            await campaign.CharacterEquipment.CountAsync() == 1
                && (await db.Equipment.AsNoTracking().SingleAsync(e => e.Id == 2)).RequiredSkill
                    == "Vacc Suit 1",
            "Loadouts and armour requirements are stored"
        );
        var store = data.Get<EquipmentService>();
        await store.SaveCharacterDetailsAsync(
            1,
            1,
            new CharacterEquipmentDetails
            {
                Equipment = new() { Id = 1 },
                Equipped = true,
                XRayOutliningAid = true,
            }
        );
        Check(
            (await store.ListDetailsForCharacterAsync(1, 1)).Single().XRayOutliningAid,
            "X-Ray Outlining Aid persists and reloads"
        );
        var everything = new CharacterEquipmentDetails
        {
            Equipment = new() { Id = 1 },
            Equipped = true,
        };
        foreach (var option in WeaponOptions.All)
            option.Set(everything, true);
        await store.SaveCharacterDetailsAsync(1, 1, everything);
        var reloaded = (await store.ListDetailsForCharacterAsync(1, 1)).Single();
        Check(
            WeaponOptions.All.All(o => o.Get(reloaded)),
            "Every accessory and quality option persists and reloads"
        );
        await store.AddToCharacterAsync(1, 1, 2);
        async Task<string?> Refused(Action<CharacterEquipmentDetails> option)
        {
            var suit = new CharacterEquipmentDetails { Equipment = new() { Id = 2 } };
            option(suit);
            try
            {
                await store.SaveCharacterDetailsAsync(1, 1, suit);
                return null;
            }
            catch (ArgumentException ex)
            {
                return ex.Message;
            }
        }
        Check(
            (await Refused(d => d.Accurate = true))?.StartsWith("Quality options") == true
                && (await Refused(d => d.Bipod = true))?.StartsWith("Attachments") == true
                && (await store.ListDetailsForCharacterAsync(1, 1))
                    .Single(d => d.Equipment.Id == 2)
                    .OptionsSummary == "",
            "Armour refuses weapon accessories and quality"
        );
        DroppedOptionColumns(Path.Combine(data.DataDirectory, "elsewhere", "options.dat"));
        var weapon = await db.Equipment.AsNoTracking().SingleAsync(e => e.Id == 1);
        Check(
            string.IsNullOrEmpty(weapon.RequiredSkill),
            "Existing weapons are not automatically categorized"
        );
        Check(
            EquipmentService.WeaponRequiredSkills.SequenceEqual(
                new[]
                {
                    "Gun Combat (Archaic)",
                    "Gun Combat (Energy)",
                    "Gun Combat (Slug)",
                    "Athletics (Dexterity)",
                    "Melee (Blade)",
                    "Melee (Bludgeon)",
                    "Melee (Unarmed)",
                }
            ),
            "Weapon category choices"
        );
        foreach (var required in EquipmentService.WeaponRequiredSkills)
        {
            weapon.RequiredSkill = required;
            weapon = await store.SaveAsync(weapon);
            Check(
                (await db.Equipment.AsNoTracking().SingleAsync(e => e.Id == 1)).RequiredSkill
                    == required,
                "Weapon category persists: " + required
            );
        }
        foreach (var empty in new string?[] { null, "", "  " })
        {
            weapon.RequiredSkill = empty;
            weapon = await store.SaveAsync(weapon);
            Check(
                (await db.Equipment.AsNoTracking().SingleAsync(e => e.Id == 1)).RequiredSkill
                    is null,
                "Clearing weapon category stores null"
            );
        }
        var legacy = new CharacterEquipmentDetails
        {
            Equipped = true,
            Equipment = new()
            {
                Kind = EquipmentKind.Weapon,
                Range = 100,
                RequiredSkill = "",
            },
        };
        Check(
            !EquipmentSkillRules.LacksEquippedWeaponSkill([], legacy),
            "Blank weapon requirements never produce a warning"
        );
        weapon.RequiredSkill = "Broker";
        var rejected = false;
        try
        {
            await store.SaveAsync(weapon);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Check(rejected, "Invalid weapon skill category rejected");
        var entry = new CharacterEquipmentDetails
        {
            Equipped = true,
            Equipment = new EquipmentItem
            {
                Kind = EquipmentKind.Weapon,
                Range = 100,
                RequiredSkill = "Melee",
            },
        };
        Check(
            !EquipmentSkillRules.LacksEquippedWeaponSkill([new(0, 1, "Melee", 0)], entry),
            "Selected skill category overrides range-based inference"
        );
        Check(
            EquipmentSkillRules.LacksEquippedWeaponSkill(
                [new(0, 1, "Gun Combat (Slug)", 2)],
                entry
            ),
            "Wrong weapon skill family still highlights"
        );
        var slug = new EquipmentItem
        {
            Kind = EquipmentKind.Weapon,
            RequiredSkill = "Gun Combat (Slug)",
        };
        Check(
            EquipmentSkillRules.WeaponTraining([new(0, 1, "Gun Combat (Slug)", 2)], slug)
                == WeaponSkillMatch.Exact,
            "Exact specialization uses default colour"
        );
        Check(
            EquipmentSkillRules.WeaponTraining([new(0, 1, "Gun Combat", 0)], slug)
                == WeaponSkillMatch.Basic,
            "Generic knowledge uses orange"
        );
        Check(
            EquipmentSkillRules.WeaponTraining([new(0, 1, "Gun Combat (Energy)", 3)], slug)
                == WeaponSkillMatch.Basic,
            "Related specialization uses orange"
        );
        Check(
            EquipmentSkillRules.WeaponTraining([new(0, 1, "Jack-of-All-Trades", 3)], slug)
                == WeaponSkillMatch.Unskilled,
            "Jack alone remains red"
        );
        Check(
            EquipmentSkillRules.WeaponTraining([], new EquipmentItem { RequiredSkill = null })
                == WeaponSkillMatch.Exact,
            "No requirement uses default colour"
        );
        Check(
            EquipmentSkillRules.WeaponTraining([new(0, 1, "Melee (Blade)", 2)], entry.Equipment)
                == WeaponSkillMatch.Exact,
            "Generic Melee requirement accepts implied base knowledge"
        );
        Check(
            EquipmentSkillRules.WeaponTraining([new(0, 1, " gun combat(SLUG) ", 1)], slug)
                == WeaponSkillMatch.Exact,
            "Exact matching is case and spacing tolerant"
        );
        Console.WriteLine(
            "Nullable weapon skill migration, existing loadouts, category validation, save/clear and explicit skill checks passed."
        );
    }
}
