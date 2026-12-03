using System;
using System.Collections.Generic;
using System.Text;

namespace MTU.Core;

public class SearchResult
{
    /// <summary>The abbreviation of the sector the result is, or is in.</summary>
    public string SectorAbbreviation { get; set; } = string.Empty;
    public string SectorName { get; set; } = string.Empty;
    public string SubsectorLetter { get; set; } = string.Empty;
    public string SubsectorName { get; set; } = string.Empty;
    public string SystemName { get; set; } = string.Empty;
    public string SectorHex { get; set; } = string.Empty;
    public string SubsectorHex { get; set; } = string.Empty;

    /// <summary>The main world's UWP, for system results.</summary>
    public string Uwp { get; set; } = string.Empty;

    /// <summary>True for a system, which has a hex.</summary>
    public bool IsSystem => SectorHex.Length > 0;

    /// <summary>True for a subsector, which has a letter and no hex.</summary>
    public bool IsSubsector => !IsSystem && SubsectorLetter.Length > 0;

    public string DisplayText
    {
        get
        {
            if (IsSystem)
                return $"{SystemName} ({SectorName} [{SubsectorLetter}], {SubsectorName} {SubsectorHex})";
            if (IsSubsector)
                return $"{SubsectorName} ({SectorName} [{SubsectorLetter}])";
            return $"{SectorName}";
        }
    }

    /// <summary>First line of a search list item: the system, subsector or sector name.</summary>
    public string Title =>
        IsSystem ? SystemName
        : IsSubsector ? SubsectorName
        : SectorName;

    /// <summary>The type badge at the right of the first line: System, Subsector or Sector.</summary>
    public string Kind =>
        IsSystem ? "System"
        : IsSubsector ? "Subsector"
        : "Sector";

    /// <summary>
    /// Second line: the sector, sector hex and UWP for a system ("Spinward Marches 1910 - A788899-C"),
    /// otherwise just the kind of result.
    /// </summary>
    public string Detail =>
        !IsSystem ? Kind
        : string.IsNullOrWhiteSpace(Uwp) ? $"{SectorName} {SectorHex}"
        : $"{SectorName} {SectorHex} - {Uwp}";

    public override string ToString() => DisplayText;
}
