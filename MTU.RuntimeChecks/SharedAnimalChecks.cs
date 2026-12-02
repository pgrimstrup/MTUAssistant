using Microsoft.EntityFrameworkCore;
using MTU.Core;
using MTU.Core.Data;

public static class SharedAnimalChecks
{
    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    private static async Task Rejected(Func<Task> action, string message)
    {
        var rejected = false;
        try
        {
            await action();
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        Check(rejected, message);
    }

    public static async Task RunAsync()
    {
        await using var data = await TestData.CreateAsync("Origin", "Second", "Third");
        var animals = data.Get<AnimalService>();
        var scenes = data.Get<SceneService>();
        var id = await animals.SaveAsync(
            new Animal(
                0,
                "Beast",
                10,
                "Herbivore",
                "Grazer",
                "",
                [],
                TokenImage: SceneImageChecks.Png(16, 16)
            )
        );
        var animal = (await animals.ListAsync()).Single();
        Check(animal.Id == id && animal.Name == "Beast", "Animals are stored in the core data");
        await animals.SaveAsync(
            animal with
            {
                Name = "Shared Beast",
                Speed = 12,
                Description = "Shared description",
            }
        );
        animal = (await animals.GetAsync(id))!;
        Check(
            animal is { Name: "Shared Beast", Speed: 12, Description: "Shared description" },
            "Animal details can be edited"
        );
        await animals.SaveSkillAsync(new CharacterSkill(0, id, "Melee (Natural)", 2));
        var skill = (await animals.ListSkillsAsync(id)).Single();
        await animals.SaveSkillAsync(skill with { Level = 3 });
        Check(
            (await animals.ListSkillsAsync(id)).Single().Level == 3
                && (await animals.GetAsync(id))!.Skills!.Single().Level == 3,
            "Animal skills can be listed and edited"
        );
        await Rejected(
            () => animals.SaveSkillAsync(new CharacterSkill(0, id, "melee (natural)", 1)),
            "An animal cannot have two skills of the same name"
        );
        await animals.DeleteSkillAsync(id, skill.Id);
        Check(!(await animals.ListSkillsAsync(id)).Any(), "Animal skills can be removed");
        await animals.SaveAttacksAsync(id, [new NaturalAttack("Bite", "2D")]);
        Check(
            (await animals.GetAsync(id))!.NaturalAttacks.Single().Name == "Bite",
            "Natural attacks can be edited"
        );
        await Rejected(
            () => animals.SaveAttacksAsync(id + 1000, []),
            "Attacks of a missing animal are rejected"
        );
        Check(
            await scenes.AnimalTokenImageAsync(id) is not null,
            "Animal token images are available"
        );
        var one = await scenes.SaveAsync(
            new SceneInput { CampaignId = 1, Name = "Home" },
            SceneImageChecks.Png(16, 16)
        );
        var two = await scenes.SaveAsync(
            new SceneInput { CampaignId = 2, Name = "Away" },
            SceneImageChecks.Png(16, 16)
        );
        Check(
            (await scenes.NpcChoicesAsync(1)).Single() is { IsAnimal: true } choice
                && choice.CharacterId == id
                && (await scenes.NpcChoicesAsync(3)).Single().CharacterId == id,
            "Animals appear in the combat picker of every campaign"
        );
        var local = await scenes.AddAnimalInstanceAsync(1, one.Id, id);
        var remote = await scenes.AddAnimalInstanceAsync(2, two.Id, id);
        var remoteTwo = await scenes.AddAnimalInstanceAsync(2, two.Id, id);
        Check(
            remote.IsAnimal
                && remoteTwo.Id != remote.Id
                && (await scenes.CombatantsAsync(2, two.Id)).Count == 2,
            "Animals support independent multiple instances in every campaign"
        );
        Check(
            await scenes.SceneTokenImageAsync(2, remote.Id) is not null
                && await scenes.SceneTokenImageAsync(1, remote.Id) is null,
            "An animal instance's token image is served for its own campaign only"
        );
        await scenes.PositionCombatantAsync(2, two.Id, remote.Id, 2, 2);
        await scenes.RenameNpcInstanceAsync(2, two.Id, remote.Id, "Away Beast");
        await scenes.SetCombatantVisibilityAsync(2, two.Id, remote.Id, false);
        remote = (await scenes.CombatantsAsync(2, two.Id)).Single(e => e.Id == remote.Id);
        Check(
            remote.Column == 2 && remote.Name == "Away Beast" && !remote.IsVisible,
            "Animal instances support placement, names and visibility"
        );
        await scenes.MoveTravellersHereAsync(2, two.Id);
        Check(
            (await scenes.CombatantsAsync(1, one.Id)).Single().Id == local.Id,
            "Traveller transfer never moves animal instances"
        );
        await Rejected(
            () => scenes.PositionCombatantAsync(1, two.Id, remote.Id, 3, 3),
            "Animal instances do not expose another campaign's scene"
        );
        await Rejected(
            () => scenes.AddAnimalInstanceAsync(2, two.Id, id + 1000),
            "A missing animal cannot be added to combat"
        );
        await scenes.RemoveNpcInstanceAsync(2, two.Id, remoteTwo.Id);
        Check(
            (await scenes.CombatantsAsync(2, two.Id)).Single().Id == remote.Id,
            "Animal instances can be removed from their scene independently"
        );
        await animals.DeleteAsync(id);
        Check(
            !(await animals.ListAsync()).Any()
                && !await data.Core.AnimalSkills.AnyAsync()
                && !await data.Core.AnimalAttacks.AnyAsync()
                && !(await scenes.CombatantsAsync(1, one.Id)).Any()
                && !(await scenes.CombatantsAsync(2, two.Id)).Any(),
            "Deleting an animal removes it, its records and its scene instances in every campaign"
        );
        Console.WriteLine(
            "Shared animal storage, skills, attacks, tokens, combat instances in every campaign and deletion passed."
        );
    }
}
