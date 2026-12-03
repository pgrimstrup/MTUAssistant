using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

public enum DataFileKind
{
    ChartedSpace,
    CoreData,
    Campaign,
}

/// <summary>A data file that can be downloaded. CampaignId is set for a campaign file.</summary>
public sealed record DataFileInfo(
    DataFileKind Kind,
    int? CampaignId,
    string FileName,
    string Holds,
    long Bytes,
    DateTime ModifiedUtc
);

/// <summary>A count of one kind of row in an uploaded file, shown before it replaces anything.</summary>
public sealed record DataFileCount(string Label, long Count);

/// <summary>An uploaded file that has passed its checks and waits in the transfer folder to be put
/// in place with <see cref="DataFileTransfer.CommitAsync"/> or dropped with
/// <see cref="DataFileTransfer.Discard"/>. ReplacesFileName is the file it takes the place of, or
/// null for a campaign that is new here.</summary>
public sealed record StagedDataFile(
    string Path,
    DataFileKind Kind,
    string? ReplacesFileName,
    string? CampaignName,
    int? ReplacesCampaignId,
    IReadOnlyList<DataFileCount> Contents
);

/// <summary>A consistent copy of a data file, ready to send. The copy is deleted when the stream is
/// disposed.</summary>
public sealed record DataFileCopy(string FileName, Stream Stream);

/// <summary>Downloads and uploads of the shared and campaign data files, for backing them up and
/// for moving them to another machine. A download is a copy made with SQLite's backup, so it is
/// consistent even while the file is being written. An upload is saved to the transfer folder,
/// recognised by its migration history, checked and brought up to the current schema there, and
/// only then moved over the file it replaces. Registered as a singleton; sign-in accounts
/// (user-auth.dat) and the key ring are never transferred.</summary>
public sealed class DataFileTransfer
{
    /// <summary>The largest upload accepted, 1 GB.</summary>
    public const long MaxUploadBytes = 1024L * 1024 * 1024;

    private const string NotRecognised =
        "This isn't a charted-space, core-data or campaign file from MTU Assistant.";
    private const string Damaged = "This file is damaged, so it wasn't uploaded.";
    private const string NoLongerAvailable = "This upload is no longer available. Upload it again.";

    private readonly MtuDataPaths paths;
    private readonly CampaignDatabases campaigns;
    private readonly SystemDataProvider catalogue;
    private readonly SemaphoreSlim gate = new(1, 1);

    public DataFileTransfer(
        MtuDataPaths paths,
        CampaignDatabases campaigns,
        SystemDataProvider catalogue
    )
    {
        this.paths = paths;
        this.campaigns = campaigns;
        this.catalogue = catalogue;
        // Anything left from an earlier run was never put in place.
        DeleteFolder(paths.TransferDirectory);
    }

    /// <summary>The files that can be downloaded: charted-space.dat, core-data.dat and each
    /// campaign's file, campaigns in name order.</summary>
    public IReadOnlyList<DataFileInfo> List()
    {
        var files = new List<DataFileInfo>
        {
            Info(
                DataFileKind.ChartedSpace,
                null,
                paths.ChartedSpacePath,
                "Sector data from Traveller Map"
            ),
            Info(
                DataFileKind.CoreData,
                null,
                paths.CoreDataPath,
                "Supply Catalog, Cover Protection, and Animals and Creatures"
            ),
        };
        files.AddRange(
            campaigns
                .List()
                .Select(f => Info(DataFileKind.Campaign, f.Id, f.Path, $"Campaign: {f.Name}"))
        );
        return files;
    }

    /// <summary>Makes a copy of a data file to download, using SQLite's backup so that the copy is
    /// consistent, and opens it. The file itself is only read. Throws ArgumentException when the
    /// campaign no longer exists.</summary>
    public Task<DataFileCopy> OpenCopyAsync(
        DataFileKind kind,
        int? campaignId = null,
        CancellationToken cancellationToken = default
    )
    {
        var source = kind switch
        {
            DataFileKind.ChartedSpace => paths.ChartedSpacePath,
            DataFileKind.CoreData => paths.CoreDataPath,
            _ => campaignId is { } id && campaigns.Find(id) is { } file
                ? file.Path
                : throw new ArgumentException("The selected campaign no longer exists."),
        };
        return Task.Run(
            () =>
            {
                Directory.CreateDirectory(paths.TransferDirectory);
                var copy = Path.Combine(paths.TransferDirectory, $"{Guid.NewGuid():N}.copy");
                try
                {
                    using (var from = new SqliteConnection(Unpooled(source, readOnly: true)))
                    using (var to = new SqliteConnection(Unpooled(copy, readOnly: false)))
                    {
                        from.Open();
                        to.Open();
                        from.BackupDatabase(to);
                    }
                    Stream stream = new FileStream(
                        copy,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read | FileShare.Delete,
                        81920,
                        FileOptions.Asynchronous
                            | FileOptions.SequentialScan
                            | FileOptions.DeleteOnClose
                    );
                    return new DataFileCopy(Path.GetFileName(source), stream);
                }
                catch
                {
                    TryDelete(copy);
                    throw;
                }
            },
            cancellationToken
        );
    }

    /// <summary>Saves an upload to the transfer folder and checks it: it must be a sound SQLite
    /// file with the migration history of one of the three kinds of data file, no newer than this
    /// app. An older file is brought up to the current schema there. Nothing in the data folder
    /// changes until the result is committed. Throws ArgumentException, with a message for the
    /// GM, when the file is refused; nothing is kept in that case.</summary>
    public async Task<StagedDataFile> StageAsync(
        Stream upload,
        long maxBytes = MaxUploadBytes,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default
    )
    {
        var folder = Path.Combine(paths.TransferDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "upload.dat");
        try
        {
            await using (
                var file = new FileStream(
                    path,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    FileOptions.Asynchronous
                )
            )
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await upload.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                        throw new ArgumentException(
                            $"This file is larger than the {FormatSize(maxBytes)} limit."
                        );
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    progress?.Report(total);
                }
            }
            return await Task.Run(() => Inspect(path), cancellationToken);
        }
        catch
        {
            DeleteFolder(folder);
            throw;
        }
    }

    /// <summary>Puts a staged upload in place and returns the name of the file it now is. Charted
    /// space and core data replace the current file, and the shared catalogue is reloaded after
    /// new charted space. A campaign replaces the campaign with exactly the same name, keeping its
    /// ID and active flag, or is added as another campaign. Throws ArgumentException when the file
    /// it replaces is in use or the campaigns have changed since the upload was checked; the old
    /// file is then left as it was. Either way the staged upload is gone afterwards.</summary>
    public async Task<string> CommitAsync(
        StagedDataFile staged,
        CancellationToken cancellationToken = default
    )
    {
        var folder = StagingFolder(staged);
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(staged.Path))
                throw new ArgumentException(NoLongerAvailable);
            switch (staged.Kind)
            {
                case DataFileKind.ChartedSpace:
                    Replace(staged.Path, paths.ChartedSpacePath);
                    try
                    {
                        await catalogue.ReloadAsync(CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            $"{MtuDataPaths.ChartedSpaceFileName} was replaced, but the sector catalogue could not be reloaded from it. Restart MTU Assistant. {ex.Message}",
                            ex
                        );
                    }
                    return MtuDataPaths.ChartedSpaceFileName;
                case DataFileKind.CoreData:
                    Replace(staged.Path, paths.CoreDataPath);
                    return MtuDataPaths.CoreDataFileName;
                default:
                    try
                    {
                        var imported = campaigns.Import(staged.Path, staged.ReplacesCampaignId);
                        return Path.GetFileName(imported.Path);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        throw InUse(staged.ReplacesFileName ?? "The campaign file", ex);
                    }
            }
        }
        finally
        {
            gate.Release();
            DeleteFolder(folder);
        }
    }

    /// <summary>Drops a staged upload that will not be committed.</summary>
    public void Discard(StagedDataFile staged) => DeleteFolder(StagingFolder(staged));

    /// <summary>A file size for display: bytes below 1 KB, then KB, MB or GB to one decimal.</summary>
    public static string FormatSize(long bytes) =>
        bytes switch
        {
            < 1024 => $"{bytes:N0} bytes",
            < 1024 * 1024 => $"{bytes / 1024d:0.#} KB",
            < 1024L * 1024 * 1024 => $"{bytes / (1024d * 1024):0.#} MB",
            _ => $"{bytes / (1024d * 1024 * 1024):0.#} GB",
        };

    private static DataFileInfo Info(DataFileKind kind, int? campaignId, string path, string holds)
    {
        var file = new FileInfo(path);
        return new DataFileInfo(
            kind,
            campaignId,
            file.Name,
            holds,
            file.Exists ? file.Length : 0,
            file.Exists ? file.LastWriteTimeUtc : DateTime.MinValue
        );
    }

    private static void Replace(string source, string target)
    {
        try
        {
            CampaignDatabases.ReplaceFile(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw InUse(Path.GetFileName(target), ex);
        }
    }

    private static ArgumentException InUse(string name, Exception inner) =>
        new($"{name} is in use, so it was left as it was. Wait a moment and upload again.", inner);

    /// <summary>The folder of a staged upload, which must be one this service created.</summary>
    private string StagingFolder(StagedDataFile staged)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(staged.Path));
        if (
            folder is null
            || !string.Equals(
                Path.GetDirectoryName(folder),
                Path.GetFullPath(paths.TransferDirectory),
                StringComparison.OrdinalIgnoreCase
            )
        )
            throw new ArgumentException(NoLongerAvailable);
        return folder;
    }

    private StagedDataFile Inspect(string path)
    {
        if (!HasSqliteHeader(path))
            throw new ArgumentException(NotRecognised);
        List<string> applied;
        try
        {
            using var connection = new SqliteConnection(Unpooled(path, readOnly: false));
            connection.Open();
            applied = Strings(
                connection,
                "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\""
            );
            if (applied.Count == 0)
                throw new ArgumentException(NotRecognised);
            if (Strings(connection, "PRAGMA integrity_check(1)") is not ["ok"])
                throw new ArgumentException(Damaged);
            if (Strings(connection, "PRAGMA foreign_key_check").Count > 0)
                throw new ArgumentException(
                    "This file has rows that refer to missing rows, so it wasn't uploaded."
                );
        }
        catch (SqliteException ex)
        {
            // 11 is SQLITE_CORRUPT. Anything else (not a database, no history table) is some
            // other kind of file.
            throw new ArgumentException(ex.SqliteErrorCode == 11 ? Damaged : NotRecognised, ex);
        }

        using var charted = new ChartedSpaceDbContext(Options<ChartedSpaceDbContext>(path));
        using var core = new CoreDataDbContext(Options<CoreDataDbContext>(path));
        using var campaign = new CampaignDbContext(Options<CampaignDbContext>(path));
        // Each kind of file starts from its own baseline migration.
        DataFileContext db =
            new DataFileContext[] { charted, core, campaign }.FirstOrDefault(c =>
                applied.Contains(c.Database.GetMigrations().First())
            ) ?? throw new ArgumentException(NotRecognised);
        var known = db.Database.GetMigrations().ToHashSet();
        if (applied.Any(id => !known.Contains(id)))
            throw new ArgumentException(
                "This file was saved by a newer version of MTU Assistant. Update the app, then upload it again."
            );
        try
        {
            if (db == campaign)
                CampaignSectorKeys.Prepare(path, paths.ChartedSpacePath);
            db.MigrateIfNeeded();
            if (db == charted)
                return new StagedDataFile(
                    path,
                    DataFileKind.ChartedSpace,
                    MtuDataPaths.ChartedSpaceFileName,
                    null,
                    null,
                    [
                        new("Sectors", charted.Sectors.Count()),
                        new("Subsectors", charted.Subsectors.Count()),
                        new("Systems", charted.Systems.Count()),
                    ]
                );
            if (db == core)
                return new StagedDataFile(
                    path,
                    DataFileKind.CoreData,
                    MtuDataPaths.CoreDataFileName,
                    null,
                    null,
                    [
                        new("Supply Catalog items", core.Equipment.Count()),
                        new("Cover Protection entries", core.CoverProtections.Count()),
                        new("Animals and Creatures", core.Animals.Count()),
                    ]
                );
            var rows = campaign.Campaigns.AsNoTracking().OrderBy(c => c.Id).Take(2).ToList();
            if (rows.Count != 1 || string.IsNullOrWhiteSpace(rows[0].Name))
                throw new ArgumentException("A campaign file must hold exactly one campaign.");
            var replaces = campaigns.List().FirstOrDefault(f => f.Name == rows[0].Name);
            return new StagedDataFile(
                path,
                DataFileKind.Campaign,
                replaces is null ? null : Path.GetFileName(replaces.Path),
                rows[0].Name,
                replaces?.Id,
                [
                    new("Travellers", campaign.Characters.Count(c => !c.IsNpc)),
                    new("Patrons and Enemies", campaign.Characters.Count(c => c.IsNpc)),
                    new("Scenes", campaign.Scenes.Count()),
                    new("Starships", campaign.Starships.Count()),
                ]
            );
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
        {
            throw new ArgumentException(
                $"This file can't be read as a current MTU Assistant data file. {ex.Message}",
                ex
            );
        }
    }

    private static bool HasSqliteHeader(string path)
    {
        using var stream = File.OpenRead(path);
        var header = new byte[16];
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header.AsSpan().SequenceEqual("SQLite format 3\0"u8);
    }

    private static List<string> Strings(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(reader.GetString(0));
        return rows;
    }

    /// <summary>A connection string that keeps no pooled connection, so the file can be moved or
    /// deleted as soon as the connection closes.</summary>
    private static string Unpooled(string path, bool readOnly) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();

    private static DbContextOptions<T> Options<T>(string path)
        where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseSqlite(Unpooled(path, readOnly: false)).Options;

    /// <summary>Removes a folder if it can. A pooled connection can still hold a staged file that
    /// a campaign import read, so the pools are closed before a second try; what is still left
    /// then is removed after a restart.</summary>
    private static void DeleteFolder(string folder)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SqliteConnection.ClearAllPools();
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
