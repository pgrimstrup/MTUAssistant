using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace MTU.Core.Data;

/// <summary>A campaign data file as found in the user's folder. Key is the file name without its
/// extension; the rest comes from the file's Campaigns row.</summary>
public sealed record CampaignFile(
    string Key,
    string Name,
    int Day,
    int Year,
    int? LocationSectorId,
    string? LocationHex
);

/// <summary>The campaign data files in the user's folder: finds, creates, renames and deletes them,
/// and remembers which one is current. Each campaign is one .dat file named after the campaign's
/// slug. Files in the folder that are not campaign files are never touched.</summary>
public sealed partial class CampaignLibrary(DataLocations locations)
{
    public const string DefaultCampaignName = "Default Campaign";
    private const string FallbackSlug = "campaign";

    private readonly Lock gate = new();
    private string? current;

    /// <summary>The key of the campaign in use, or null when there is none.</summary>
    public string? CurrentKey
    {
        get
        {
            lock (gate)
                return current;
        }
    }

    /// <summary>The current campaign's data file. Throws when no campaign is selected.</summary>
    public string CurrentPath =>
        locations.CampaignPath(
            CurrentKey ?? throw new InvalidOperationException("No campaign is selected.")
        );

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex KeyPattern();

    /// <summary>True for a valid campaign key: lowercase letters and digits in hyphen-separated
    /// words. Anything else is rejected before it is used in a path.</summary>
    public static bool IsKey(string? value) =>
        value is { Length: > 0 and <= 150 } && KeyPattern().IsMatch(value);

    /// <summary>True when the key is valid and its data file is in the user's folder.</summary>
    public bool Exists(string? key) => IsKey(key) && File.Exists(locations.CampaignPath(key!));

    public string PathFor(string key) =>
        IsKey(key)
            ? locations.CampaignPath(key)
            : throw new ArgumentException("This is not a valid campaign.");

    /// <summary>The file name for a campaign name: lowercase words joined by hyphens, keeping only
    /// letters and digits. "Default Campaign" gives "default-campaign".</summary>
    public static string Slug(string? name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        void EndWord()
        {
            if (word.Length > 0)
                words.Add(word.ToString());
            word.Clear();
        }
        // Decomposing first lets an accented letter keep its base letter: "é" becomes "e".
        foreach (var c in (name ?? "").Normalize(NormalizationForm.FormD))
        {
            if (char.IsWhiteSpace(c) || c is '-' or '_' or '/' or '\\')
                EndWord();
            else if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
                word.Append(c);
            else if (c is >= 'A' and <= 'Z')
                word.Append(char.ToLowerInvariant(c));
        }
        EndWord();
        var slug = string.Join('-', words);
        if (slug.Length > 100)
            slug = slug[..100].Trim('-');
        if (slug.Length == 0)
            return FallbackSlug;
        // Windows keeps a few names for devices, whatever the extension.
        return WindowsDeviceNames().IsMatch(slug) ? $"{slug}-{FallbackSlug}" : slug;
    }

    [GeneratedRegex("^(con|prn|aux|nul|com[0-9]|lpt[0-9])$")]
    private static partial Regex WindowsDeviceNames();

    /// <summary>Every campaign file in the user's folder, by name. A file whose name doesn't match
    /// its campaign's slug is renamed to match.</summary>
    public IReadOnlyList<CampaignFile> List()
    {
        lock (gate)
        {
            if (!Directory.Exists(locations.UserDirectory))
                return [];
            var found = new List<(string Path, CampaignFile File)>();
            foreach (
                var path in Directory
                    .EnumerateFiles(locations.UserDirectory)
                    .Where(p =>
                        Path.GetExtension(p)
                            .Equals(
                                DataLocations.CampaignExtension,
                                StringComparison.OrdinalIgnoreCase
                            )
                    )
                    .OrderBy(p => p, StringComparer.Ordinal)
            )
                if (ReadCampaign(path) is { } file)
                    found.Add((path, file));
            var result = new List<CampaignFile>();
            foreach (var (path, file) in found)
                if (MatchFileName(path, file) is { } key)
                    result.Add(file with { Key = key });
            return result
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.Key, StringComparer.Ordinal)
                .ToArray();
        }
    }

    /// <summary>Selects the campaign to use at startup: the one remembered from last time, failing
    /// that the first by name, and when the folder has no campaign at all, a new Default Campaign.</summary>
    public CampaignFile EnsureCurrent()
    {
        lock (gate)
        {
            // Listing first lets the settings follow a remembered file that had to be renamed.
            var campaigns = List();
            var remembered = current ?? ReadSettings();
            var chosen =
                campaigns.FirstOrDefault(c => c.Key == remembered)
                ?? campaigns.FirstOrDefault()
                ?? Create(DefaultCampaignName, 1, 1105, null, null);
            Select(chosen.Key);
            return chosen;
        }
    }

    /// <summary>Creates a campaign file named after the campaign's slug. It is not selected.</summary>
    public CampaignFile Create(
        string name,
        int day,
        int year,
        int? locationSectorId,
        string? locationHex
    )
    {
        lock (gate)
        {
            var key = Slug(name);
            var path = locations.CampaignPath(key);
            if (File.Exists(path))
                throw new ArgumentException(
                    $"A data file named {key}{DataLocations.CampaignExtension} already exists. Choose another campaign name."
                );
            try
            {
                DataFile.Migrate<CampaignDbContext>(
                    path,
                    o => new CampaignDbContext(o),
                    locations.Durable
                );
                using var db = new CampaignDbContext(
                    DataFile.Options<CampaignDbContext>(path, readOnly: false, locations.Durable)
                );
                db.Campaigns.Add(
                    new CampaignEntity
                    {
                        Name = name,
                        Day = day,
                        Year = year,
                        LocationSectorId = locationSectorId,
                        LocationHex = locationHex,
                    }
                );
                db.SaveChanges();
            }
            catch
            {
                // Don't leave a half-made file behind to be mistaken for a campaign.
                File.Delete(path);
                throw;
            }
            return new(key, name, day, year, locationSectorId, locationHex);
        }
    }

    /// <summary>Makes a campaign the current one, bringing its file up to the latest schema first,
    /// and remembers the choice for the next start.</summary>
    public void Select(string key)
    {
        lock (gate)
        {
            var path = PathFor(key);
            if (ReadCampaign(path) is null)
                throw new ArgumentException("This campaign's data file is no longer available.");
            DataFile.Migrate<CampaignDbContext>(
                path,
                o => new CampaignDbContext(o),
                locations.Durable
            );
            if (current == key && ReadSettings() == key)
                return;
            current = key;
            WriteSettings(current);
        }
    }

    /// <summary>Renames a campaign's data file to match a new campaign name and returns the new
    /// key. The caller has already checked with <see cref="RequireFreeName"/> and saved the name
    /// inside the file.</summary>
    public string Rename(string key, string name)
    {
        lock (gate)
        {
            var target = Slug(name);
            if (target == key)
                return key;
            RequireFreeName(key, name);
            File.Move(PathFor(key), locations.CampaignPath(target));
            if (current == key)
            {
                current = target;
                WriteSettings(current);
            }
            return target;
        }
    }

    /// <summary>Throws when another file already has the name this campaign name needs.</summary>
    public void RequireFreeName(string? key, string name)
    {
        var target = Slug(name);
        if (target != key && File.Exists(locations.CampaignPath(target)))
            throw new ArgumentException(
                $"A data file named {target}{DataLocations.CampaignExtension} already exists. Choose another campaign name."
            );
    }

    /// <summary>Deletes a campaign's data file. When it was the current campaign, the first of the
    /// remaining campaigns becomes current, or none.</summary>
    public void Delete(string key)
    {
        lock (gate)
        {
            var path = PathFor(key);
            if (ReadCampaign(path) is null)
                throw new ArgumentException("This campaign's data file is no longer available.");
            File.Delete(path);
            if (current != key)
                return;
            current = null;
            if (List().FirstOrDefault() is { } next)
                Select(next.Key);
            else
                WriteSettings(null);
        }
    }

    /// <summary>Gives a campaign file the name its campaign calls for, and returns the key it ends
    /// up with. When another file already has that name, a numbered name is used. Null leaves the
    /// file out: it could not be given a name that works as a key.</summary>
    private string? MatchFileName(string path, CampaignFile file)
    {
        var key = file.Key;
        var slug = Slug(file.Name);
        if (key == slug)
            return key;
        // A file sharing its campaign name with another keeps the numbered name it was given.
        if (
            key.StartsWith(slug + "-", StringComparison.Ordinal)
            && int.TryParse(
                key.AsSpan(slug.Length + 1),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out _
            )
            && File.Exists(locations.CampaignPath(slug))
        )
            return key;
        var target = slug;
        // A name that differs only by case is the same file on Windows, so it is never "taken".
        for (
            var number = 2;
            File.Exists(locations.CampaignPath(target))
                && !target.Equals(key, StringComparison.OrdinalIgnoreCase);
            number++
        )
            target = $"{slug}-{number}";
        try
        {
            File.Move(path, locations.CampaignPath(target));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // In use, or not ours to rename. It stays usable under its own name if that is a key.
            return IsKey(key) ? key : null;
        }
        if (current == key)
        {
            current = target;
            WriteSettings(current);
        }
        else if (current is null && ReadSettings() == key)
            WriteSettings(target);
        return target;
    }

    /// <summary>Reads the campaign a file holds, or null when the file is not a campaign file:
    /// not a SQLite database, or one without the campaign baseline in its migration history (the
    /// old single-file mtu.dat, for one).</summary>
    private static CampaignFile? ReadCampaign(string path)
    {
        if (!IsRollbackJournalDatabase(path))
            return null;
        try
        {
            using var connection = new SqliteConnection(
                DataFile.ConnectionString(path, readOnly: true)
            );
            connection.Open();
            using (var history = connection.CreateCommand())
            {
                history.CommandText =
                    "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory'";
                if (Convert.ToInt64(history.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                    return null;
                history.CommandText =
                    "SELECT COUNT(*) FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = $id";
                history.Parameters.AddWithValue("$id", CampaignDbContext.BaselineMigration);
                if (Convert.ToInt64(history.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                    return null;
            }
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT \"Name\", \"Day\", \"Year\", \"LocationSectorId\", \"LocationHex\" FROM \"Campaigns\" ORDER BY \"Id\" LIMIT 1";
            using var reader = command.ExecuteReader();
            if (!reader.Read())
                return null;
            return new(
                Path.GetFileNameWithoutExtension(path),
                reader.GetString(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4)
            );
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>True when the file's header says it is a SQLite database using the rollback
    /// journal, as every campaign file is. The header is read as plain bytes: even a read-only
    /// SQLite connection leaves -shm and -wal files beside a write-ahead-log database, which is
    /// what the old mtu.dat is, and a file that isn't ours must not be touched at all.</summary>
    private static bool IsRollbackJournalDatabase(string path)
    {
        Span<byte> header = stackalloc byte[20];
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            if (
                stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
            )
                return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        // Bytes 18 and 19 are the write and read format versions: 1 for rollback journal, 2 for WAL.
        return header[..16].SequenceEqual("SQLite format 3\0"u8)
            && header[18] == 1
            && header[19] == 1;
    }

    private sealed record Settings(string? CurrentCampaign);

    private static readonly JsonSerializerOptions SettingsFormat = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    /// <summary>The campaign remembered in the settings file, or null.</summary>
    private string? ReadSettings()
    {
        try
        {
            return File.Exists(locations.SettingsPath)
                ? JsonSerializer
                    .Deserialize<Settings>(File.ReadAllText(locations.SettingsPath), SettingsFormat)
                    ?.CurrentCampaign
                : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    private void WriteSettings(string? key)
    {
        Directory.CreateDirectory(locations.UserDirectory);
        File.WriteAllText(
            locations.SettingsPath,
            JsonSerializer.Serialize(new Settings(key), SettingsFormat)
        );
    }
}
