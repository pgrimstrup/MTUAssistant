using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MTU.Core;
using MTU.Core.Data;

public static class WeaponSkillChecks
{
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
