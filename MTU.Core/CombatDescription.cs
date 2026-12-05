using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core.Data;

namespace MTU.Core;

public sealed record DescriptionField(string Label, string Value);

public sealed record CombatDescription(
    int Id,
    int CampaignId,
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
    public async Task<CombatDescription> DescribeCombatantAsync(int campaignId, int sceneId, int id)
    {
        await using var db = files.Open(campaignId);
        var token =
            await Combatants(db, campaignId, sceneId)
                .AsNoTracking()
                .Include(t => t.Character)
                .SingleOrDefaultAsync(t => t.Id == id)
            ?? throw new ArgumentException("Choose a combatant in this scene.");
        var overview = new List<DescriptionField>();
        var attributes = new List<DescriptionField>();
        var rows = new List<DescriptionField>();
        if (token.AnimalId is { } animalId)
        {
            var animal =
                (await AnimalService.LoadAsync(scopes, [animalId])).GetValueOrDefault(animalId)
                ?? throw new ArgumentException("Choose a combatant in this scene.");
            var animalSkills = (animal.Skills ?? [])
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Select(s => s.Name + " " + s.Level)
                .ToArray();
            var animalSkillText =
                animalSkills.Length == 0 ? "None" : string.Join(", ", animalSkills);
            overview.Add(new("Animal", token.Name));
            overview.Add(new("Hits", animal.Hits.ToString()));
            overview.Add(new("Speed", animal.Speed + "m"));
            rows.Add(new("Skills", animalSkillText));
            rows.Add(
                new(
                    "Attacks",
                    animal.NaturalAttacks.Count == 0
                        ? "None"
                        : string.Join(", ", animal.NaturalAttacks.Select(a => a.Name))
                )
            );
            rows.Add(
                new("Behaviour", AnimalTypes.Normalize(animal.AnimalType) + ", " + animal.Behaviour)
            );
            return new(
                token.Id,
                campaignId,
                animalId,
                token.Name,
                animal.TokenImage != null,
                true,
                overview,
                attributes,
                animalSkillText,
                rows,
                animal.Description
            );
        }
        var character = token.Character!;
        var skills = await db
            .CharacterSkills.AsNoTracking()
            .Where(s => s.CharacterId == character.Id)
            .OrderBy(s => s.Name)
            .Select(s => s.Name + " " + s.Level)
            .ToArrayAsync();
        var skillText = skills.Length == 0 ? "None" : string.Join(", ", skills);
        var name = character.IsNpc ? token.Name : character.Name;
        string description;
        {
            var npc = await db
                .NPCs.AsNoTracking()
                .SingleOrDefaultAsync(n => n.CharacterId == character.Id);
            var today = await db
                .Campaigns.Where(c => c.Id == campaignId)
                .Select(c => new { c.Year, c.Day })
                .SingleAsync();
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
            // Described with its Attribute Augments, as the Combat Tracker counts it.
            var upp = AugmentRules.EffectiveUpp(
                character.Upp,
                (await AugmentService.LoadAsync(db, [character.Id]))[character.Id]
            );
            var labels = new[] { "STR", "DEX", "END", "INT", "EDU", "SOC", "PSI" };
            foreach (var index in new[] { 0, 3, 1, 4, 2, 5, 6 })
                if (index < 6 || upp.Length > index)
                    attributes.Add(
                        new(
                            labels[index],
                            index < upp.Length
                            && "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ".IndexOf(
                                char.ToUpperInvariant(upp[index])
                            )
                                is var value
                            && value >= 0
                                ? value.ToString()
                                : "—"
                        )
                    );
            var gearIds = await db
                .CharacterEquipment.AsNoTracking()
                .Where(e => e.CharacterId == character.Id && e.Equipped)
                .Select(e => e.EquipmentId)
                .ToArrayAsync();
            await using var scope = scopes.CreateAsyncScope();
            var gear = await scope
                .ServiceProvider.GetRequiredService<CoreDataDbContext>()
                .Equipment.AsNoTracking()
                .Where(e => gearIds.Contains(e.Id))
                .ToArrayAsync();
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
            description = character.Description;
        }
        return new(
            token.Id,
            campaignId,
            character.Id,
            name,
            character.TokenImage != null,
            false,
            overview,
            attributes,
            skillText,
            rows,
            description
        );
    }
}
