namespace MTU.Core.Data;

/// <summary>Where the data files live. The data directory is part of the repository and holds the
/// two shared files, charted-space.dat and core-data.dat. The user directory holds one file per
/// campaign and the settings file that remembers which campaign is current.</summary>
public sealed record DataLocations(string DataDirectory, string UserDirectory)
{
    public const string ChartedSpaceFileName = "charted-space.dat";
    public const string CoreDataFileName = "core-data.dat";
    public const string CampaignExtension = ".dat";
    public const string SettingsFileName = "settings.json";
    public const string DataDirectoryName = "data";

    /// <summary>The user folder name is lowercase so it is the same folder on Linux as on Windows.</summary>
    public const string UserDirectoryName = "mtu";

    /// <summary>False skips the wait for each write to reach the disk. Only for checks that work on
    /// temporary files.</summary>
    public bool Durable { get; init; } = true;

    public string ChartedSpacePath => Path.Combine(DataDirectory, ChartedSpaceFileName);
    public string CoreDataPath => Path.Combine(DataDirectory, CoreDataFileName);
    public string SettingsPath => Path.Combine(UserDirectory, SettingsFileName);

    public string CampaignPath(string key) => Path.Combine(UserDirectory, key + CampaignExtension);

    /// <summary>%LOCALAPPDATA%\mtu on Windows and ~/.local/share/mtu on Linux.</summary>
    public static string DefaultUserDirectory { get; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            UserDirectoryName
        );

    /// <summary>Finds the repository's data directory by walking up from a folder inside it. The
    /// first folder that already holds a data file wins; failing that, the data folder beside the
    /// solution file; failing that, a data folder under the starting folder.</summary>
    public static string FindDataDirectory(string startDirectory)
    {
        var start = Path.GetFullPath(startDirectory);
        string? besideSolution = null;
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
        {
            var candidate = Path.Combine(folder.FullName, DataDirectoryName);
            if (
                File.Exists(Path.Combine(candidate, ChartedSpaceFileName))
                || File.Exists(Path.Combine(candidate, CoreDataFileName))
            )
                return candidate;
            if (besideSolution is null && folder.EnumerateFiles("*.slnx").Any())
                besideSolution = candidate;
        }
        return besideSolution ?? Path.Combine(start, DataDirectoryName);
    }

    /// <summary>The default locations, with either folder replaced when one is given.</summary>
    public static DataLocations Default(
        string startDirectory,
        string? dataDirectory = null,
        string? userDirectory = null
    ) =>
        new(
            string.IsNullOrWhiteSpace(dataDirectory)
                ? FindDataDirectory(startDirectory)
                : Path.GetFullPath(dataDirectory),
            string.IsNullOrWhiteSpace(userDirectory)
                ? DefaultUserDirectory
                : Path.GetFullPath(userDirectory)
        );
}
