using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

/// <summary>A campaign data file and the details of its one Campaigns row.</summary>
public sealed record CampaignFile(
    int Id,
    string Name,
    int Day,
    int Year,
    string? LocationSector,
    string? LocationHex,
    bool IsActive,
    string Path
);

/// <summary>Finds, opens, creates, renames and deletes the campaign data files in the campaigns
/// directory. A campaign's ID is the ID of its Campaigns row; IDs are kept unique across the files,
/// so a file copied in from elsewhere whose ID is already taken is given a new one. Registered as a
/// singleton: the index of files is shared, and changes to it are serialized.</summary>
public sealed class CampaignDatabases
{
    private readonly Lock gate = new();
    private readonly HashSet<string> migrated = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<int, CampaignFile> index = [];

    public CampaignDatabases(MtuDataPaths paths)
    {
        Paths = paths;
        Directory.CreateDirectory(paths.CampaignsDirectory);
    }

    public MtuDataPaths Paths { get; }

    /// <summary>The campaign-slug of a name: lowercase letters and digits, with a hyphen between
    /// words and every other character removed. "Another Campaign!!" is "another-campaign".</summary>
    public static string Slug(string name)
    {
        var builder = new StringBuilder();
        var pendingHyphen = false;
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            var lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (pendingHyphen && builder.Length > 0)
                    builder.Append('-');
                builder.Append(lower);
                pendingHyphen = false;
            }
            else if (char.IsWhiteSpace(c) || c is '-' or '_')
                pendingHyphen = true;
        }
        return builder.Length == 0 ? "campaign" : builder.ToString();
    }

    /// <summary>The file name for a campaign called name: its slug, with -1, -2 and so on added
    /// while the name is taken by a campaign with a different name. A file whose campaign has
    /// exactly this name may be reused. taken maps the file names in use to their campaign names
    /// (null when the file cannot be read).</summary>
    public static string FileName(string name, IReadOnlyDictionary<string, string?> taken)
    {
        var slug = Slug(name);
        for (var suffix = 0; ; suffix++)
        {
            var candidate =
                (suffix == 0 ? slug : $"{slug}-{suffix}") + MtuDataPaths.CampaignExtension;
            if (!taken.TryGetValue(candidate, out var owner) || owner == name)
                return candidate;
        }
    }

    /// <summary>Every campaign file, sorted by name. Only the first campaign flagged as active, in
    /// that order, is reported as active. Files that are not campaign files are skipped.</summary>
    public IReadOnlyList<CampaignFile> List()
    {
        lock (gate)
            return Scan();
    }

    public CampaignFile? Find(int campaignId)
    {
        lock (gate)
        {
            if (!index.ContainsKey(campaignId))
                Scan();
            return index.GetValueOrDefault(campaignId);
        }
    }

    /// <summary>Opens a campaign's file. The caller disposes the context.</summary>
    public CampaignDbContext Open(int campaignId) =>
        Find(campaignId) is { } file
            ? new CampaignDbContext(CampaignDbContext.Options(file.Path))
            : throw new ArgumentException("The selected campaign no longer exists.");

    /// <summary>Creates a campaign file holding one new campaign and returns it. The campaign is
    /// made the active one when active is true.</summary>
    public CampaignFile Create(
        string name,
        int day = 1,
        int year = 1105,
        string? locationSector = null,
        string? locationHex = null,
        bool active = true
    )
    {
        lock (gate)
        {
            var files = Scan();
            var id = files.Select(f => f.Id).DefaultIfEmpty(0).Max() + 1;
            var path = Path.Combine(Paths.CampaignsDirectory, FileName(name, Taken(null)));
            if (File.Exists(path))
                DeleteFiles(path);
            try
            {
                using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
                {
                    db.MigrateIfNeeded();
                    db.Campaigns.Add(
                        new CampaignEntity
                        {
                            Id = id,
                            Name = name,
                            Day = day,
                            Year = year,
                            LocationSector = locationSector,
                            LocationHex = locationHex,
                            IsActive = active,
                        }
                    );
                    db.SaveChanges();
                }
                ReserveIdRange(path, id);
                migrated.Add(path);
                if (active)
                    foreach (var other in files)
                        SetActiveFlag(other.Path, false);
            }
            catch
            {
                DeleteFiles(path);
                throw;
            }
            Scan();
            return index[id];
        }
    }

    /// <summary>Renames a campaign, renaming its file to match. Returns the updated file.</summary>
    public CampaignFile Rename(int campaignId, string name)
    {
        lock (gate)
        {
            Scan();
            var file =
                index.GetValueOrDefault(campaignId)
                ?? throw new ArgumentException("The selected campaign no longer exists.");
            using (var db = new CampaignDbContext(CampaignDbContext.Options(file.Path)))
            {
                var row = db.Campaigns.Single(c => c.Id == campaignId);
                row.Name = name;
                db.SaveChanges();
            }
            var target = Path.Combine(Paths.CampaignsDirectory, FileName(name, Taken(file.Path)));
            if (!string.Equals(target, file.Path, StringComparison.OrdinalIgnoreCase))
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(target))
                    DeleteFiles(target);
                File.Move(file.Path, target);
                migrated.Remove(file.Path);
                migrated.Add(target);
            }
            else if (!string.Equals(target, file.Path, StringComparison.Ordinal))
            {
                // Only the case differs; move through a temporary name so the change sticks.
                SqliteConnection.ClearAllPools();
                var temporary = file.Path + ".rename";
                File.Move(file.Path, temporary);
                File.Move(temporary, target);
                migrated.Remove(file.Path);
                migrated.Add(target);
            }
            Scan();
            return index[campaignId];
        }
    }

    /// <summary>Deletes a campaign's file. When it was the active campaign, the first remaining
    /// campaign by name becomes active.</summary>
    public void Delete(int campaignId)
    {
        lock (gate)
        {
            var file =
                Scan().SingleOrDefault(f => f.Id == campaignId)
                ?? throw new ArgumentException("The selected campaign no longer exists.");
            DeleteFiles(file.Path);
            migrated.Remove(file.Path);
            var remaining = Scan();
            if (file.IsActive && remaining.Count > 0 && !remaining.Any(f => f.IsActive))
            {
                SetActiveFlag(remaining[0].Path, true);
                Scan();
            }
        }
    }

    /// <summary>Makes one campaign the active campaign and clears the flag in every other file.</summary>
    public void Activate(int campaignId)
    {
        lock (gate)
        {
            var files = Scan();
            var target =
                files.SingleOrDefault(f => f.Id == campaignId)
                ?? throw new ArgumentException("The selected campaign no longer exists.");
            // Clear the others first so that at most one file is ever flagged.
            foreach (var other in files.Where(f => f.Id != campaignId))
                SetActiveFlag(other.Path, false);
            SetActiveFlag(target.Path, true);
            Scan();
        }
    }

    /// <summary>Brings a campaign file in from outside the campaigns directory, moving it into
    /// place. The campaign it replaces is the one with exactly the same name; replacesCampaignId
    /// is what the caller expects that to be (null to add a campaign), and the import is refused
    /// when the campaigns have changed since. A replacement takes over the old campaign's ID and
    /// active flag. An added campaign keeps its ID unless that is taken, and is not made active
    /// unless it is the only campaign. Returns the campaign as it is now listed.</summary>
    public CampaignFile Import(string sourcePath, int? replacesCampaignId)
    {
        lock (gate)
        {
            var files = Scan();
            var incoming =
                ReadCampaign(sourcePath)
                ?? throw new ArgumentException("This file holds no campaign.");
            var existing = files.FirstOrDefault(f => f.Name == incoming.Name);
            if (existing?.Id != replacesCampaignId)
                throw new ArgumentException(
                    "The campaigns have changed since this file was checked. Upload it again."
                );
            string path;
            if (existing is not null)
            {
                if (incoming.Id != existing.Id)
                    Renumber(sourcePath, incoming.Id, existing.Id);
                ReserveIdRange(sourcePath, existing.Id);
                SetActiveFlag(sourcePath, existing.IsActive);
                path = existing.Path;
                ReplaceFile(sourcePath, path);
            }
            else
            {
                if (files.Any(f => f.Id == incoming.Id))
                {
                    var id = files.Max(f => f.Id) + 1;
                    Renumber(sourcePath, incoming.Id, id);
                    ReserveIdRange(sourcePath, id);
                }
                SetActiveFlag(sourcePath, files.Count == 0);
                path = Path.Combine(Paths.CampaignsDirectory, FileName(incoming.Name, Taken(null)));
                SqliteConnection.ClearAllPools();
                File.Move(sourcePath, path);
            }
            // Check the file's schema again when it is next listed.
            migrated.Remove(path);
            return Scan()
                .Single(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Runs an action against every campaign file, one at a time.</summary>
    public async Task ForEachAsync(Func<CampaignDbContext, Task> action)
    {
        foreach (var file in List())
        {
            await using var db = new CampaignDbContext(CampaignDbContext.Options(file.Path));
            await action(db);
        }
    }

    /// <summary>Removes every campaign's use of a Supply Catalog item that has been deleted from
    /// the core data: the cross-file version of a cascading foreign key.</summary>
    public Task EquipmentDeletedAsync(int equipmentId) =>
        ForEachAsync(async db =>
        {
            using (db.Write())
                await db
                    .CharacterEquipment.Where(e => e.EquipmentId == equipmentId)
                    .ExecuteDeleteAsync();
        });

    /// <summary>Removes every campaign's tokens of an animal that has been deleted from the core
    /// data, as a cascading foreign key would.</summary>
    public Task AnimalDeletedAsync(int animalId) =>
        ForEachAsync(async db =>
        {
            using (db.Write())
                await db.SceneTokens.Where(t => t.AnimalId == animalId).ExecuteDeleteAsync();
        });

    /// <summary>Reads a file's one campaign, or null when the file is not a campaign file.</summary>
    internal static CampaignEntity? ReadCampaign(string path)
    {
        using var db = new CampaignDbContext(CampaignDbContext.Options(path));
        return db.Campaigns.AsNoTracking().OrderBy(c => c.Id).FirstOrDefault();
    }

    /// <summary>How many row IDs each campaign file has to itself. See <see cref="ReserveIdRange"/>.</summary>
    public const int IdRange = 1_000_000;

    /// <summary>Starts the new row IDs of every table in a campaign file at campaignId × IdRange, or
    /// after the rows already there if that is higher. Each campaign file numbers its rows itself, so
    /// without this, Traveller 1 or Scene 1 would exist in every campaign; with it, a row's ID still
    /// names one row across all campaigns, as it did in the single mtu.dat.</summary>
    internal static void ReserveIdRange(string path, int campaignId)
    {
        var start = (long)campaignId * IdRange;
        if (start > int.MaxValue - IdRange)
            return;
        using var connection = new SqliteConnection(MtuDataPaths.ConnectionString(path));
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$start", start);
        // Every table with an AUTOINCREMENT key, except the one-row Campaigns table.
        command.CommandText = """
            CREATE TEMP TABLE IF NOT EXISTS "IdTables" ("Name" TEXT);
            DELETE FROM temp."IdTables";
            INSERT INTO temp."IdTables"
                SELECT "name" FROM sqlite_master
                WHERE "type" = 'table' AND "sql" LIKE '%AUTOINCREMENT%' AND "name" <> 'Campaigns';
            INSERT INTO sqlite_sequence ("name", "seq")
                SELECT "Name", $start FROM temp."IdTables"
                WHERE "Name" NOT IN (SELECT "name" FROM sqlite_sequence);
            UPDATE sqlite_sequence SET "seq" = $start
                WHERE "name" IN (SELECT "Name" FROM temp."IdTables") AND "seq" < $start;
            DROP TABLE temp."IdTables";
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>Deletes a SQLite file and its journal files, closing pooled connections first so
    /// that Windows lets the file go.</summary>
    internal static void DeleteFiles(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
            if (File.Exists(path + suffix))
                File.Delete(path + suffix);
    }

    /// <summary>Puts one SQLite file in place of another. The old file is first moved aside to
    /// &lt;target&gt;.replaced, with any journal files, so a journal is never left beside a file it
    /// does not belong to. It is moved back if the new file cannot be put in place, and deleted
    /// only once the new file is there, so a failure leaves the old file as it was. Pooled
    /// connections are closed first so that Windows lets the file go; a file that is still open
    /// there stops the replacement with an IOException before anything has moved.</summary>
    internal static void ReplaceFile(string source, string target)
    {
        SqliteConnection.ClearAllPools();
        var aside = target + ".replaced";
        var moved = new List<string>();
        try
        {
            foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
                if (File.Exists(target + suffix))
                {
                    File.Move(target + suffix, aside + suffix, overwrite: true);
                    moved.Add(suffix);
                }
            MovePersistently(source, target);
        }
        catch
        {
            foreach (var suffix in moved)
                MovePersistently(aside + suffix, target + suffix);
            throw;
        }
        foreach (var suffix in moved)
        {
            try
            {
                File.Delete(aside + suffix);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The new file is in place; a leftover .replaced file is harmless.
            }
        }
    }

    /// <summary>Moves a file over whatever is at the destination. A write that began while the
    /// destination was missing can have created an empty file there and hold it for a moment, so
    /// this closes the pooled connections and tries again before giving up.</summary>
    private static void MovePersistently(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 10 && IsHeld(ex))
            {
                Thread.Sleep(50);
                SqliteConnection.ClearAllPools();
            }
        }
    }

    /// <summary>True for the failures of a move that waiting can cure: the file is open elsewhere.
    /// A missing file or folder stays missing.</summary>
    private static bool IsHeld(Exception ex) =>
        ex is UnauthorizedAccessException
        || ex is IOException and not FileNotFoundException and not DirectoryNotFoundException;

    private Dictionary<string, string?> Taken(string? except)
    {
        var taken = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (
            var path in Directory.EnumerateFiles(
                Paths.CampaignsDirectory,
                "*" + MtuDataPaths.CampaignExtension
            )
        )
            if (!string.Equals(path, except, StringComparison.OrdinalIgnoreCase))
                taken[Path.GetFileName(path)] = index
                    .Values.FirstOrDefault(f =>
                        string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)
                    )
                    ?.Name;
        return taken;
    }

    private IReadOnlyList<CampaignFile> Scan()
    {
        Directory.CreateDirectory(Paths.CampaignsDirectory);
        var known = index.Values.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        var found = new List<(string Path, CampaignEntity Campaign)>();
        foreach (
            var path in Directory
                .EnumerateFiles(Paths.CampaignsDirectory, "*" + MtuDataPaths.CampaignExtension)
                .Order(StringComparer.OrdinalIgnoreCase)
        )
        {
            try
            {
                if (migrated.Add(path))
                {
                    // A file from before sectors were named by abbreviation needs the map first.
                    CampaignSectorKeys.Prepare(path, Paths.ChartedSpacePath);
                    using var db = new CampaignDbContext(CampaignDbContext.Options(path));
                    db.MigrateIfNeeded();
                }
                if (ReadCampaign(path) is { } campaign)
                    found.Add((path, campaign));
            }
            catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
            {
                // Not a campaign file, or one that cannot be read: leave it alone.
                migrated.Remove(path);
            }
        }
        // Files already known keep their IDs; a newcomer whose ID is taken gets a new one.
        var used = new HashSet<int>();
        var ordered = found
            .OrderBy(f => known.TryGetValue(f.Path, out var k) && k.Id == f.Campaign.Id ? 0 : 1)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var next = found.Select(f => f.Campaign.Id).DefaultIfEmpty(0).Max();
        var result = new List<CampaignFile>();
        foreach (var (path, campaign) in ordered)
        {
            if (!used.Add(campaign.Id))
            {
                var id = ++next;
                Renumber(path, campaign.Id, id);
                ReserveIdRange(path, id);
                campaign.Id = id;
                used.Add(id);
            }
            result.Add(
                new CampaignFile(
                    campaign.Id,
                    campaign.Name,
                    campaign.Day,
                    campaign.Year,
                    campaign.LocationSector,
                    campaign.LocationHex,
                    campaign.IsActive,
                    path
                )
            );
        }
        result.Sort(
            (a, b) =>
                string.Compare(a.Name, b.Name, StringComparison.Ordinal) is var byName and not 0
                    ? byName
                    : a.Id.CompareTo(b.Id)
        );
        var active = result.FindIndex(f => f.IsActive);
        result = result.Select((f, i) => f with { IsActive = i == active }).ToList();
        index = result.ToDictionary(f => f.Id);
        return result;
    }

    private static void Renumber(string path, int from, int to)
    {
        using var connection = new SqliteConnection(MtuDataPaths.ConnectionString(path));
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$from", from);
        command.Parameters.AddWithValue("$to", to);
        command.CommandText = """
            PRAGMA defer_foreign_keys = ON;
            UPDATE "Campaigns" SET "Id" = $to WHERE "Id" = $from;
            UPDATE "Characters" SET "CampaignId" = $to WHERE "CampaignId" = $from;
            UPDATE "Scenes" SET "CampaignId" = $to WHERE "CampaignId" = $from;
            UPDATE "Starships" SET "CampaignId" = $to WHERE "CampaignId" = $from;
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void SetActiveFlag(string path, bool active)
    {
        using var db = new CampaignDbContext(CampaignDbContext.Options(path));
        using (db.Write())
            db.Campaigns.ExecuteUpdate(s => s.SetProperty(c => c.IsActive, active));
    }
}
