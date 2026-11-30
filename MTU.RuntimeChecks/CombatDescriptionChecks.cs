using System.Text.Json;
using MTU.Core;
using MTU.Core.Data;

public static class CombatDescriptionChecks
{
    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    public static async Task RunAsync()
    {
        // Two campaigns are two data files; "Home" is the one in use.
        using var data = new TestData("Away");
        var awayCampaign = data.Campaign.Key;
        var homeCampaign = data.AddCampaign("Home");
        var characters = data.Characters;
        await characters.SaveAsync(
            new Character(
                0,
                "Player",
                "Traveller",
                "Human",
                "A98765",
                0,
                Description: "First line\nSecond line"
            )
        );
        var traveller = (await characters.ListAsync()).Single();
        Check(
            traveller.Description == "First line\nSecond line",
            "Traveller multiline description persists"
        );
        var npcs = data.Npcs;
        await npcs.SaveAsync(
            new Npc(
                new Character(
                    0,
                    "",
                    "Guard",
                    "Human",
                    "987654",
                    0,
                    Description: "Guard description"
                ),
                Gender: "Female",
                Quirks1: "Alert",
                Age: 35
            )
        );
        var npc = (await npcs.ListAsync()).Single();
        Check(npc.Character.Description == "Guard description", "NPC description persists");
        var weapon = new EquipmentItem
        {
            Kind = EquipmentKind.Weapon,
            Name = "Rifle",
            Damage = "3D+2",
            Traits = "Auto 3, Bulky",
        };
        var armour = new EquipmentItem
        {
            Kind = EquipmentKind.Armour,
            Name = "Cloth",
            Protection = 8,
            RequiredSkill = "Vacc Suit 1",
        };
        await using (var core = data.Core.Write())
        {
            core.Equipment.AddRange(weapon, armour);
            await core.SaveChangesAsync();
        }
        await using var db = data.Campaign.Write();
        db.CharacterEquipment.AddRange(
            new CharacterEquipmentEntity
            {
                CharacterId = npc.Character.Id,
                EquipmentId = weapon.Id,
                Equipped = true,
            },
            new CharacterEquipmentEntity
            {
                CharacterId = npc.Character.Id,
                EquipmentId = armour.Id,
                Equipped = true,
            }
        );
        await db.SaveChangesAsync();
        var scenes = data.Scenes;
        var scene = await scenes.SaveAsync(
            new SceneInput { Name = "Test" },
            SceneImageChecks.Png(16, 16)
        );
        await scenes.MoveTravellersHereAsync(scene.Id);
        var npcToken = await scenes.AddCharacterAsync(scene.Id, npc.Character.Id);
        await scenes.RenameNpcInstanceAsync(scene.Id, npcToken.Id, "Guard Alpha");
        var block = await scenes.DescribeCombatantAsync(scene.Id, npcToken.Id);
        Check(
            block.Name == "Guard Alpha"
                && block.Description == "Guard description"
                && block.Overview.Single(f => f.Label == "Gender").Value == "Female"
                && block.Overview.Single(f => f.Label == "Age").Value == "35"
                && block.Attributes.Single(f => f.Label == "STR").Value == "9",
            "NPC stat block has instance name, demographics and attributes"
        );
        Check(
            block.Rows.Single(f => f.Label == "Weapons").Value == "Rifle (Auto 3, Bulky)"
                && block.Rows.Single(f => f.Label == "Armour").Value == "Cloth (Vacc Suit 1)"
                && !JsonSerializer.Serialize(block).Contains("3D+2"),
            "Description payload excludes weapon damage and armour protection"
        );
        var travellerToken = (await scenes.CombatantsAsync(scene.Id)).Single(e => !e.IsNpc);
        var travellerBlock = await scenes.DescribeCombatantAsync(scene.Id, travellerToken.Id);
        Check(
            travellerBlock.Description == traveller.Description
                && travellerBlock.Attributes.Single(f => f.Label == "STR").Value == "10",
            "Traveller stat block decodes extended attributes and description"
        );
        Check(
            block.CampaignKey == homeCampaign
                && block.CharacterId == npc.Character.Id
                && travellerBlock.CampaignKey == homeCampaign,
            "A stat block names its campaign and character for the token image address"
        );
        // An animal of the shared bestiary, put on a scene of the other campaign.
        var animals = data.Animals;
        await animals.SaveAsync(
            new Animal(
                new Character(0, "", "Beast", "Animal", "", 0, Speed: 9),
                20,
                "Carnivore",
                "Hunter",
                "Large (+1)",
                [new NaturalAttack("Bite", "2D")],
                "Animal description"
            )
        );
        var animal = (await animals.ListAsync()).Single();
        data.Use(awayCampaign);
        var away = await scenes.SaveAsync(
            new SceneInput { Name = "Away" },
            SceneImageChecks.Png(16, 16)
        );
        var beast = await scenes.AddCharacterAsync(
            away.Id,
            SceneActor.ForAnimal(animal.Character.Id)
        );
        var animalBlock = await scenes.DescribeCombatantAsync(away.Id, beast.Id);
        Check(
            animalBlock.IsAnimal
                && animalBlock.CampaignKey == awayCampaign
                && animalBlock.CharacterId == SceneActor.ForAnimal(animal.Character.Id)
                && animalBlock.Overview.Single(f => f.Label == "Hits").Value == "20"
                && animalBlock.Overview.Single(f => f.Label == "Speed").Value == "9m"
                && animalBlock.Description == "Animal description"
                && animalBlock.Rows.Single(f => f.Label == "Attacks").Value == "Bite"
                && animalBlock.Rows.Single(f => f.Label == "Behaviour").Value
                    == "Carnivore, Hunter",
            "Shared animals use the animal layout and description in any campaign"
        );
        // Back in the first campaign, the other campaign's token is out of reach. Scene Ids
        // match across the two files, so the token Id is what tells them apart.
        data.Use(homeCampaign);
        var rejected = false;
        try
        {
            await scenes.DescribeCombatantAsync(away.Id, beast.Id + 100);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Check(
            rejected
                && !(await scenes.CombatantsAsync(scene.Id)).Any(e => e.IsAnimal)
                && (await data.Animals.ListAsync()).Single().Character.Id == animal.Character.Id,
            "Descriptions respect scene campaign boundaries while the bestiary is shared"
        );
        await characters.SaveAsync(traveller with { Description = "" });
        await npcs.SaveAsync(
            npc with
            {
                Character = npc.Character with { Description = "Updated" },
            }
        );
        Check(
            (await characters.ListAsync()).Single().Description == ""
                && (await npcs.ListAsync()).Single().Character.Description == "Updated",
            "Editors can update and clear descriptions"
        );
        Console.WriteLine(
            "Combat descriptions, demographics, attributes, gear privacy, shared animals and campaign isolation passed."
        );
    }
}
