using System;
using System.Collections.Generic;
using System.Text;

namespace MTU.Core;

public class SearchResult
{
    public int SectorId { get; set; }
    public string SectorName { get; set; } = string.Empty;
    public int SubsectorId { get; set; }
    public string SubsectorLetter { get; set; } = string.Empty;
    public string SubsectorName { get; set; } = string.Empty;
    public int SystemId { get; set; }
    public string SystemName { get; set; } = string.Empty;
    public string SectorHex { get; set; } = string.Empty;
    public string SubsectorHex { get; set; } = string.Empty;

    /// <summary>The main world's UWP, for system results.</summary>
    public string Uwp { get; set; } = string.Empty;

    public string DisplayText
    {
        get
        {
            if (SystemId > 0)
                return $"{SystemName} ({SectorName} [{SubsectorLetter}], {SubsectorName} {SubsectorHex})";
            if (SubsectorId > 0)
                return $"{SubsectorName} ({SectorName} [{SubsectorLetter}])";
            return $"{SectorName}";
        }
    }

    /// <summary>First line of a search list item: the system, subsector or sector name.</summary>
    public string Title =>
        SystemId > 0 ? SystemName
        : SubsectorId > 0 ? SubsectorName
        : SectorName;

    /// <summary>The type badge at the right of the first line: System, Subsector or Sector.</summary>
    public string Kind =>
        SystemId > 0 ? "System"
        : SubsectorId > 0 ? "Subsector"
        : "Sector";

    /// <summary>
    /// Second line: the sector, sector hex and UWP for a system ("Spinward Marches 1910 - A788899-C"),
    /// otherwise just the kind of result.
    /// </summary>
    public string Detail =>
        SystemId <= 0 ? Kind
        : string.IsNullOrWhiteSpace(Uwp) ? $"{SectorName} {SectorHex}"
        : $"{SectorName} {SectorHex} - {Uwp}";

    public override string ToString() => DisplayText;
}
