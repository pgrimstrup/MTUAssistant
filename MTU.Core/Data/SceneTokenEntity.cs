namespace MTU.Core.Data;

/// <summary>A combatant of a scene. It is either one of the campaign's characters (CharacterId) or
/// an animal of the shared bestiary in core-data.dat (AnimalId), never both.</summary>
public sealed class SceneTokenEntity
{
    public int Id { get; set; }
    public int SceneId { get; set; }
    public SceneEntity Scene { get; set; } = null!;
    public int? CharacterId { get; set; }
    public CharacterEntity? Character { get; set; }

    /// <summary>An animal of core-data.dat. There is no foreign key across files, so a token whose
    /// animal has been deleted is skipped when read and pruned when its scene is opened.</summary>
    public int? AnimalId { get; set; }
    public string Name { get; set; } = "";
    public bool HasCustomName { get; set; }
    public int? InstanceNumber { get; set; }
    public bool IsVisible { get; set; } = true;
    public int? Column { get; set; }
    public int? Row { get; set; }
}
