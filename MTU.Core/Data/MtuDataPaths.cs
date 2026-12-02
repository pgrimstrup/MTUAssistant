namespace MTU.Core.Data;

/// <summary>Where MTU Assistant keeps its data files. The shared files sit in DataDirectory and each
/// campaign has its own file in the campaigns sub-directory. LegacyDatabasePath is the old single
/// mtu.dat, read once by <see cref="LegacyDataMigration"/>.</summary>
public sealed record MtuDataPaths(string DataDirectory, string LegacyDatabasePath)
{
    public const string ChartedSpaceFileName = "charted-space.dat";
    public const string CoreDataFileName = "core-data.dat";
    public const string CampaignsFolderName = "campaigns";
    public const string CampaignExtension = ".dat";
    public const string LegacyFileName = "mtu.dat";

    /// <summary>Sectors, systems and everything else from Traveller Map, shared by every campaign.</summary>
    public string ChartedSpacePath => Path.Combine(DataDirectory, ChartedSpaceFileName);

    /// <summary>The Supply Catalog, Cover Protection and animals, shared by every campaign.</summary>
    public string CoreDataPath => Path.Combine(DataDirectory, CoreDataFileName);

    public string CampaignsDirectory => Path.Combine(DataDirectory, CampaignsFolderName);

    /// <summary>%ProgramData%\mtu on Windows, /var/lib/mtu elsewhere.</summary>
    public static string DefaultDataDirectory =>
        OperatingSystem.IsWindows()
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "mtu"
            )
            : "/var/lib/mtu";

    /// <summary>%LocalAppData%\MTU\mtu.dat on Windows, ./data/mtu.dat elsewhere.</summary>
    public static string DefaultLegacyDatabasePath =>
        OperatingSystem.IsWindows()
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MTU",
                LegacyFileName
            )
            : Path.Combine(Environment.CurrentDirectory, "data", LegacyFileName);

    public static MtuDataPaths Default => new(DefaultDataDirectory, DefaultLegacyDatabasePath);

    public static string ConnectionString(string path) => $"Data Source={path}";
}
