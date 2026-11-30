using Microsoft.EntityFrameworkCore;
using MTU.Core;

/// <summary>The bestiary is in core-data.dat, so every campaign sees and edits the same animals.
/// A scene refers to an animal by Id from the campaign's own file.</summary>
public static class BestiaryChecks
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
        using var data = new TestData("Origin");
        var origin = data.Campaign.Key;
        var second = data.AddCampaign("Second");
        var third = data.AddCampaign("Third");
        data.Use(origin);
        var animals = data.Animals;
        var scenes = data.Scenes;

        var id = await animals.SaveAsync(
            new Animal(
                new Character(
                    0,
                    "",
                    "Beast",
                    "Animal",
                    "",
                    0,
                    TokenImage: SceneImageChecks.Png(16, 16)
                ),
                10,
                "Herbivore",
                "Grazer",
                "",
                []
            )
        );
        foreach (var campaign in new[] { origin, second, third })
        {
            data.Use(campaign);
            Check(
                (await animals.ListAsync()).Single().Character.Id == id,
                "An animal is listed in every campaign"
            );
        }

        // Edited from one campaign, changed in all.
        data.Use(second);
        var animal = (await animals.ListAsync()).Single();
        await animals.SaveAsync(
            animal with
            {
                Character = animal.Character with { Name = "Shared Beast", Speed = 12 },
                Description = "Shared description",
            }
        );
        data.Use(origin);
        animal = (await animals.ListAsync()).Single();
        Check(
            animal.Character.Id == id
                && animal.Character.Name == "Shared Beast"
                && animal.Character.Speed == 12
                && animal.Description == "Shared description",
            "Editing from another campaign updates the one shared animal"
        );

        data.Use(second);
        await animals.SaveSkillAsync(new CharacterSkill(0, id, "Melee (Natural)", 2));
        data.Use(third);
        var skill = (await animals.ListSkillsAsync(id)).Single();
        await animals.SaveSkillAsync(skill with { Level = 3 });
        data.Use(origin);
        Check(
            (await animals.ListSkillsAsync(id)).Single().Level == 3
                && (await animals.ListAsync()).Single().Character.Skills!.Single()
                    is { Name: "Melee (Natural)", Level: 3 },
            "Animal skills can be listed and edited from any campaign"
        );
        await Rejected(
            () => animals.SaveSkillAsync(new CharacterSkill(0, id, "melee (natural)", 1)),
            "An animal cannot have the same skill twice"
        );
        await Rejected(
            () => animals.SaveSkillAsync(new CharacterSkill(0, id + 100, "Recon", 1)),
            "A skill needs an animal that exists"
        );
        data.Use(second);
        await animals.DeleteSkillAsync(id, skill.Id);
        data.Use(third);
        Check(
            !(await animals.ListSkillsAsync(id)).Any(),
            "Animal skills can be removed from any campaign"
        );
        await animals.SaveAttacksAsync(id, [new NaturalAttack("Bite", "2D")]);
        data.Use(origin);
        Check(
            (await animals.ListAsync()).Single().NaturalAttacks.Single().Name == "Bite",
            "Natural attacks can be edited from any campaign"
        );
        await Rejected(
            () => animals.SaveAttacksAsync(id + 100, []),
            "Attacks need an animal that exists"
        );

        // In a scene the animal is known by a negative CharacterId.
        var beast = SceneActor.ForAnimal(id);
        Check(
            await scenes.TokenImageAsync(second, beast) is not null
                && await scenes.TokenImageAsync(origin, beast) is not null
                && await scenes.TokenImageAsync(origin, SceneActor.ForAnimal(id + 100)) is null,
            "An animal's token image is served whichever campaign asks"
        );
        var one = await scenes.SaveAsync(
            new SceneInput { Name = "Home" },
            SceneImageChecks.Png(16, 16)
        );
        var local = await scenes.AddCharacterAsync(one.Id, beast);
        data.Use(second);
        var two = await scenes.SaveAsync(
            new SceneInput { Name = "Away" },
            SceneImageChecks.Png(16, 16)
        );
        Check(
            (await scenes.NpcChoicesAsync()).Single()
                is { IsAnimal: true, IsNpc: true, Name: "Shared Beast" } choice
                && choice.CharacterId == beast,
            "Animals appear in every campaign's combat picker"
        );
        var remote = await scenes.AddCharacterAsync(two.Id, beast);
        var remoteTwo = await scenes.AddCharacterAsync(two.Id, beast);
        Check(
            remote.IsAnimal
                && remote.CharacterId == beast
                && remoteTwo.Id != remote.Id
                && (await scenes.CombatantsAsync(two.Id)).Count == 2,
            "An animal has independent instances in each campaign's scenes"
        );
        await scenes.PositionCombatantAsync(two.Id, remote.Id, 2, 2);
        await scenes.RenameNpcInstanceAsync(two.Id, remote.Id, "Away Beast");
        await scenes.SetCombatantVisibilityAsync(two.Id, remote.Id, false);
        remote = (await scenes.CombatantsAsync(two.Id)).Single(e => e.Id == remote.Id);
        Check(
            remote.Column == 2 && remote.Name == "Away Beast" && !remote.IsVisible,
            "Animal instances support placement, names and visibility"
        );
        await scenes.MoveTravellersHereAsync(two.Id);
        await scenes.RemoveNpcInstanceAsync(two.Id, remoteTwo.Id);
        Check(
            (await scenes.CombatantsAsync(two.Id)).Single().Id == remote.Id,
            "Instances can be removed from their scene independently"
        );
        data.Use(origin);
        Check(
            (await scenes.CombatantsAsync(one.Id)).Single() is { Name: "Shared Beast" } home
                && home.Id == local.Id,
            "What one campaign does with its instances leaves another campaign's alone"
        );

        // Deleting the animal: the campaign in use loses its tokens at once. Another campaign's
        // file isn't opened, so its tokens are skipped when read and dropped when the scene opens.
        data.Use(second);
        await animals.DeleteAsync(id);
        await using (var db = data.Campaign.Read())
            Check(
                !(await animals.ListAsync()).Any()
                    && !(await scenes.CombatantsAsync(two.Id)).Any()
                    && !await db.SceneTokens.AnyAsync(),
                "Deleting an animal removes it and its instances in the campaign in use"
            );
        data.Use(origin);
        await using (var db = data.Campaign.Read())
            Check(
                !(await animals.ListAsync()).Any()
                    && !(await scenes.CombatantsAsync(one.Id)).Any()
                    && !(await scenes.NpcChoicesAsync()).Any()
                    && await db.SceneTokens.CountAsync() == 1,
                "Another campaign's instance of a deleted animal is skipped, not an error"
            );
        await Rejected(
            () => scenes.AddCharacterAsync(one.Id, beast),
            "A deleted animal cannot be added to a scene"
        );
        await scenes.PruneInactiveTravellersAsync(one.Id);
        await using (var db = data.Campaign.Read())
            Check(
                !await db.SceneTokens.AnyAsync(),
                "Opening the scene drops the instance of the deleted animal"
            );
        await Rejected(() => animals.DeleteAsync(id), "A deleted animal can't be deleted again");
        var next = await animals.SaveAsync(
            new Animal(
                new Character(0, "", "Newcomer", "Animal", "", 0),
                5,
                "Omnivore",
                "Eater",
                "",
                []
            )
        );
        Check(next > id, "A new animal never takes the number of a deleted one");
        Console.WriteLine(
            "Shared bestiary: cross-campaign listing and editing, skills, attacks, tokens, combat instances, deletion and pruning passed."
        );
    }
}
