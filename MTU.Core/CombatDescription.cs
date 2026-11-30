using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public sealed record DescriptionField(string Label, string Value);

/// <summary>What the players are shown about a combatant. CampaignKey and CharacterId make up
/// the address of its token image.</summary>
public sealed record CombatDescription(
    int Id,
    string CampaignKey,
    int CharacterId,
    string Name,
    bool HasTokenImage,
    bool IsAnimal,
    IReadOnlyList<DescriptionField> Overview,
    IReadOnlyList<DescriptionField> Attributes,
    string Skills,
    IReadOnlyList<DescriptionField> Rows,
    string Description
);

public sealed partial class SceneService
{
    public async Task<CombatDescription> DescribeCombatantAsync(int sceneId, int id)
    {
        const string missing = "Choose a combatant in this scene.";
        var key = campaign.Key;
        await using var db = campaign.Read();
        var token =
            await Combatants(db, sceneId)
                .Include(t => t.Character)
                .SingleOrDefaultAsync(t => t.Id == id)
            ?? throw new ArgumentException(missing);
        var overview = new List<DescriptionField>();
        var attributes = new List<DescriptionField>();
        var rows = new List<DescriptionField>();
        static string SkillText(IEnumerable<CharacterSkill> skills)
        {
            var names = skills
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Select(s => s.Name + " " + s.Level)
                .ToArray();
            return names.Length == 0 ? "None" : string.Join(", ", names);
        }
        if (token.AnimalId is { } animalId)
        {
            var animal =
                (await AnimalService.FindAsync(core, [animalId])).GetValueOrDefault(animalId)
                ?? throw new ArgumentException(missing);
            var animalSkills = SkillText(animal.Character.Skills ?? []);
            overview.Add(new("Animal", token.Name));
            overview.Add(new("Hits", animal.Hits.ToString()));
            overview.Add(new("Speed", animal.Character.Speed + "m"));
            var attacks = animal.NaturalAttacks.Select(a => a.Name).ToArray();
            rows.Add(new("Skills", animalSkills));
            rows.Add(new("Attacks", attacks.Length == 0 ? "None" : string.Join(", ", attacks)));
            rows.Add(new("Behaviour", animal.AnimalType + ", " + animal.Behaviour));
            return new(
                token.Id,
                key,
                SceneActor.ForAnimal(animalId),
                token.Name,
                animal.Character.TokenImage != null,
                true,
                overview,
                attributes,
                animalSkills,
                rows,
                animal.Description
            );
        }
        var character = token.Character!;
        var skillText = SkillText(
            await db
                .CharacterSkills.Where(s => s.CharacterId == character.Id)
                .Select(s => new CharacterSkill(s.Id, s.CharacterId, s.Name, s.Level))
                .ToArrayAsync()
        );
        var name = character.IsNpc ? token.Name : character.Name;
        var npc = await db.NPCs.SingleOrDefaultAsync(n => n.CharacterId == character.Id);
        var today = await db
            .Campaigns.OrderBy(c => c.Id)
            .Select(c => new { c.Year, c.Day })
            .FirstAsync();
        var terms = await db.CareerTerms.CountAsync(t => t.CharacterId == character.Id);
        overview.Add(
            new("Species", string.IsNullOrWhiteSpace(character.Race) ? "—" : character.Race)
        );
        overview.Add(new("Gender", string.IsNullOrWhiteSpace(npc?.Gender) ? "—" : npc.Gender));
        overview.Add(
            new(
                "Age",
                npc is not null
                    ? npc.Age?.ToString() ?? "—"
                    : CharacterAge
                        .Calculate(terms, character.Birthday, today.Year, today.Day)
                        .ToString()
            )
        );
        var labels = new[] { "STR", "DEX", "END", "INT", "EDU", "SOC", "PSI" };
        foreach (var index in new[] { 0, 3, 1, 4, 2, 5, 6 })
            if (index < 6 || character.Upp.Length > index)
                attributes.Add(
                    new(
                        labels[index],
                        index < character.Upp.Length
                        && "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ".IndexOf(
                            char.ToUpperInvariant(character.Upp[index])
                        )
                            is var value
                        && value >= 0
                            ? value.ToString()
                            : "—"
                    )
                );
        var equipped = await db
            .CharacterEquipment.Where(e => e.CharacterId == character.Id && e.Equipped)
            .Select(e => e.EquipmentId)
            .ToArrayAsync();
        var gear = (await EquipmentCatalogue.FindAsync(core, equipped)).Values;
        foreach (var kind in new[] { EquipmentKind.Weapon, EquipmentKind.Armour })
        {
            var names = gear.Where(e => e.Kind == kind)
                .Select(e =>
                {
                    var detail = kind == EquipmentKind.Weapon ? e.Traits : e.RequiredSkill;
                    return string.IsNullOrWhiteSpace(detail)
                        ? e.Name
                        : $"{e.Name} ({detail.Trim()})";
                })
                .Distinct()
                .OrderBy(n => n)
                .ToArray();
            rows.Add(
                new(
                    kind == EquipmentKind.Weapon ? "Weapons" : "Armour",
                    names.Length == 0 ? "None" : string.Join(", ", names)
                )
            );
        }
        return new(
            token.Id,
            key,
            character.Id,
            name,
            character.TokenImage != null,
            false,
            overview,
            attributes,
            skillText,
            rows,
            character.Description
        );
    }
}
