namespace MTU.Core.Data;

public sealed class SceneTokenEntity
{
    public int Id { get; set; }
    public int SceneId { get; set; }
    public SceneEntity Scene { get; set; } = null!;

    /// <summary>The Traveller or NPC the token stands for, or null for an animal.</summary>
    public int? CharacterId { get; set; }
    public CharacterEntity? Character { get; set; }

    /// <summary>The core-data Animals.Id the token stands for, or null for a character. Animals
    /// live in another data file, so there is no foreign key: deleting an animal removes its
    /// tokens from every campaign.</summary>
    public int? AnimalId { get; set; }
    public string Name { get; set; } = "";
    public bool HasCustomName { get; set; }
    public int? InstanceNumber { get; set; }
    public bool IsVisible { get; set; } = true;
    public int? Column { get; set; }
    public int? Row { get; set; }
}
