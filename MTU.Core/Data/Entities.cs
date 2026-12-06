namespace MTU.Core.Data;

/// <summary>A sector. Its key is its Traveller Map abbreviation ("Spin"), which is the same in
/// every charted-space file and is what campaign data stores. Only one milieu is loaded, so the
/// abbreviation is unique.</summary>
public class SectorEntity
{
    public string Abbreviation { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public string Milieu { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Tags { get; set; }
    public string? Credits { get; set; }
    public string? Source { get; set; }

    /// <summary>Set when systems were last imported; null if only the sector list entry has been stored.</summary>
    public DateTime? DataImportedUtc { get; set; }

    public List<SectorNameEntity> Names { get; set; } = [];
    public List<SubsectorEntity> Subsectors { get; set; } = [];
    public List<AllegianceEntity> Allegiances { get; set; } = [];
    public List<SystemEntity> Systems { get; set; } = [];
    public List<BorderEntity> Borders { get; set; } = [];
    public List<RouteEntity> Routes { get; set; } = [];
    public string? Stylesheet { get; set; }
}

public class SectorNameEntity
{
    public int Id { get; set; }
    public string SectorAbbreviation { get; set; } = string.Empty;
    public SectorEntity Sector { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public string? Lang { get; set; }
    public string? Source { get; set; }
}

/// <summary>A subsector, keyed by its sector's abbreviation and its letter.</summary>
public class SubsectorEntity
{
    public string SectorAbbreviation { get; set; } = string.Empty;
    public SectorEntity Sector { get; set; } = null!;

    /// <summary>Letter A-P.</summary>
    public string Letter { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class AllegianceEntity
{
    public int Id { get; set; }
    public string SectorAbbreviation { get; set; } = string.Empty;
    public SectorEntity Sector { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Base { get; set; }
    public string? ShortName { get; set; }
}

/// <summary>A system, keyed by its sector's abbreviation and its hex within the sector.</summary>
public class SystemEntity
{
    public string SectorAbbreviation { get; set; } = string.Empty;
    public SectorEntity Sector { get; set; } = null!;

    /// <summary>Subsector letter A-P derived from the hex location.</summary>
    public string SubsectorLetter { get; set; } = string.Empty;
    public string Hex { get; set; } = string.Empty;

    /// <summary>Parsecs trailing (+) / spinward (-) of Reference (Core 0140).</summary>
    public int RelX { get; set; }

    /// <summary>Parsecs rimward (+) / coreward (-) of Reference (Core 0140).</summary>
    public int RelY { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Uwp { get; set; } = string.Empty;
    public string Remarks { get; set; } = string.Empty;
    public string Ix { get; set; } = string.Empty;
    public string Ex { get; set; } = string.Empty;
    public string Cx { get; set; } = string.Empty;
    public string N { get; set; } = string.Empty;
    public string B { get; set; } = string.Empty;
    public string Z { get; set; } = string.Empty;
    public string Pbg { get; set; } = string.Empty;
    public string W { get; set; } = string.Empty;

    /// <summary>Allegiance code; matches <see cref="AllegianceEntity.Code"/> within the same sector.</summary>
    public string A { get; set; } = string.Empty;
    public string Stellar { get; set; } = string.Empty;
}

public class BorderEntity
{
    public int Id { get; set; }
    public string SectorAbbreviation { get; set; } = string.Empty;
    public SectorEntity Sector { get; set; } = null!;
    public string Path { get; set; } = "";
    public string? Allegiance { get; set; }
    public string? Color { get; set; }
    public string? Style { get; set; }
    public string RawJson { get; set; } = "{}";
}

public class RouteEntity
{
    public int Id { get; set; }
    public string SectorAbbreviation { get; set; } = string.Empty;
    public SectorEntity Sector { get; set; } = null!;
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public int StartOffsetX { get; set; }
    public int StartOffsetY { get; set; }
    public int EndOffsetX { get; set; }
    public int EndOffsetY { get; set; }
    public string? Allegiance { get; set; }
    public string? Type { get; set; }
    public string? Color { get; set; }
    public string? Style { get; set; }
    public double? Width { get; set; }
    public string RawJson { get; set; } = "{}";
}

/// <summary>The row ID a sector had before sectors were keyed by abbreviation. Kept only so that
/// a campaign file from before then, which stores those IDs, can still be converted (see
/// CampaignSectorKeys).</summary>
public class LegacySectorIdEntity
{
    public int Id { get; set; }
    public string Abbreviation { get; set; } = string.Empty;
}

/// <summary>A campaign's saved market for one world, keyed by sector and hex so it survives
/// system-row replacement during sector imports. Sector is the sector's abbreviation ("Spin"),
/// which names the same sector in every charted-space file; that is another data file, so there is
/// no foreign key.</summary>
public class TradeMarketEntity
{
    public int Id { get; set; }
    public string Sector { get; set; } = "";
    public string Hex { get; set; } = "";
    public string Mode { get; set; } = "";
    public string ResultJson { get; set; } = "";
}

/// <summary>A campaign's transport results for one world, kept by sector and hex across data
/// refreshes. Sector is the sector's abbreviation, with no foreign key.</summary>
public class TransportMarketEntity
{
    public int Id { get; set; }
    public string Sector { get; set; } = "";
    public string Hex { get; set; } = "";
    public string Kind { get; set; } = "";
    public string ResultJson { get; set; } = "";
}

public class CampaignEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Day { get; set; } = 1;
    public int Year { get; set; } = 1105;

    /// <summary>The abbreviation of the sector the campaign is in, with LocationHex.</summary>
    public string? LocationSector { get; set; }
    public string? LocationHex { get; set; }
    public bool IsActive { get; set; }
}

public class CharacterEntity
{
    public string Description { get; set; } = "";
    public bool IsNpc { get; set; }

    public int Id { get; set; }
    public int CampaignId { get; set; }
    public CampaignEntity Campaign { get; set; } = null!;
    public string PlayerName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Race { get; set; } = "";
    public string Upp { get; set; } = "";

    /// <summary>Psionic Strength, 0 to 33, or null for a character with none. Not part of Upp.</summary>
    public int? Psi { get; set; }

    /// <summary>Day of the year the character was born on, 1 to 365.</summary>
    public int Birthday { get; set; } = 1;
    public int Speed { get; set; } = 6;

    /// <summary>How far the character can see by its own means, in metres, when clearing fog by
    /// line of sight. 0 leaves it to the scene's Ambient Light.</summary>
    public int VisualDistance { get; set; }
    public byte[]? TokenImage { get; set; }
    public bool Inactive { get; set; }
}

/// <summary>One Injury Tolerance record of a character or creature, in Sequence order. A
/// character can have any number, and the matching ones stack.</summary>
public class CharacterInjuryToleranceEntity
{
    public int Id { get; set; }
    public int CharacterId { get; set; }
    public CharacterEntity Character { get; set; } = null!;
    public int Sequence { get; set; }
    public InjuryTolerance Tolerance { get; set; }
}

/// <summary>One four-year term of a character's career, in Sequence order.</summary>
public class CareerTermEntity
{
    public int Id { get; set; }
    public int CharacterId { get; set; }
    public CharacterEntity Character { get; set; } = null!;
    public int Sequence { get; set; }
    public string Service { get; set; } = "";
    public bool SurvivalCheck { get; set; }
    public bool AdvancementCheck { get; set; }
    public bool CommissionCheck { get; set; }

    /// <summary>University and Military Academy terms only.</summary>
    public bool Graduated { get; set; }
    public bool Honors { get; set; }

    /// <summary>The first military term of a graduate who entered commissioned at O-1.</summary>
    public bool DirectEntryOfficer { get; set; }
    public string Notes { get; set; } = "";
}

public class CharacterSkillEntity
{
    public int Id { get; set; }
    public int CharacterId { get; set; }
    public CharacterEntity Character { get; set; } = null!;
    public string Name { get; set; } = "";
    public int Level { get; set; }
}

/// <summary>One Augment of a Traveller or NPC. Target is the characteristic label or skill name
/// of an Attribute or Skill Augment, and empty for the other types.</summary>
public class CharacterAugmentEntity
{
    public int Id { get; set; }
    public int CharacterId { get; set; }
    public CharacterEntity Character { get; set; } = null!;
    public string Name { get; set; } = "";
    public AugmentType Type { get; set; }
    public string Target { get; set; } = "";
    public int Dm { get; set; }
    public AugmentExceptions Exceptions { get; set; }
}

public class CharacterEquipmentEntity
{
    public bool XRayOutliningAid { get; set; }
    public bool Equipped { get; set; }
    public int Quantity { get; set; } = 1;
    public bool Scope { get; set; }
    public bool LaserSight { get; set; }
    public bool HolographicSight { get; set; }
    public bool Phud { get; set; }
    public bool SmartTracker { get; set; }

    public bool Bipod { get; set; }
    public bool Gyrostabiliser { get; set; }
    public bool GyrostabiliserRig { get; set; }
    public bool ShoulderStock { get; set; }
    public bool Accurate { get; set; }
    public bool Deadly { get; set; }
    public bool LongRange { get; set; }
    public bool Improvised { get; set; }
    public int CharacterId { get; set; }
    public CharacterEntity Character { get; set; } = null!;

    /// <summary>A core-data Equipment.Id. The Supply Catalog lives in another data file, so there
    /// is no foreign key: deleting an item removes these rows from every campaign.</summary>
    public int EquipmentId { get; set; }
}

public class NpcEntity
{
    public NpcType Type { get; set; }
    public int? Age { get; set; }
    public int CharacterId { get; set; }
    public CharacterEntity Character { get; set; } = null!;
    public string Occupation { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Quirks1 { get; set; } = "";
    public string Quirks2 { get; set; } = "";
    public NpcSkillLevel SkillLevel { get; set; } = NpcSkillLevel.Novice;
}

/// <summary>An animal or creature in the shared core data. Animals are not characters, though they
/// share a name, speed, token, skills and Injury Tolerance; every campaign can use them.</summary>
public class AnimalEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Speed { get; set; } = 6;
    public byte[]? TokenImage { get; set; }
    public int Hits { get; set; }
    public string AnimalType { get; set; } = "Herbivore";
    public string Behaviour { get; set; } = "Eater";
    public string Traits { get; set; } = "";
}

public class AnimalAttackEntity
{
    public int Id { get; set; }
    public int AnimalId { get; set; }
    public AnimalEntity Animal { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Damage { get; set; } = "";
}

public class AnimalSkillEntity
{
    public int Id { get; set; }
    public int AnimalId { get; set; }
    public AnimalEntity Animal { get; set; } = null!;
    public string Name { get; set; } = "";
    public int Level { get; set; }
}

/// <summary>One Injury Tolerance record of an animal, in Sequence order.</summary>
public class AnimalInjuryToleranceEntity
{
    public int Id { get; set; }
    public int AnimalId { get; set; }
    public AnimalEntity Animal { get; set; } = null!;
    public int Sequence { get; set; }
    public InjuryTolerance Tolerance { get; set; }
}
