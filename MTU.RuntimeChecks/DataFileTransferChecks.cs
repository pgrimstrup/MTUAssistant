using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

/// <summary>Downloading and uploading the data files: consistent copies that leave the file
/// untouched, uploads that are recognised, checked and put in place, campaigns that are added or
/// replaced, and the files that are refused.</summary>
public static class DataFileTransferChecks
{
    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    public static async Task RunAsync()
    {
        await DownloadsAsync();
        await SharedFilesAsync();
        await CampaignFilesAsync();
        await RefusedUploadsAsync();
        Console.WriteLine(
            "Data file downloads, charted-space and core-data uploads, adding and replacing campaigns by upload, and refused uploads passed."
        );
    }

    private static async Task DownloadsAsync()
    {
        await using var data = await TestData.CreateAsync("Alpha", "Beta");
        await AddRegina(data);
        var transfer = data.Get<DataFileTransfer>();
        var listed = transfer.List();
        Check(
            listed
                .Select(f => (f.Kind, f.CampaignId, f.FileName))
                .SequenceEqual([
                    (DataFileKind.ChartedSpace, null, "charted-space.dat"),
                    (DataFileKind.CoreData, null, "core-data.dat"),
                    (DataFileKind.Campaign, 1, "alpha.dat"),
                    (DataFileKind.Campaign, 2, "beta.dat"),
                ])
                && listed.All(f => f.Bytes > 0 && f.ModifiedUtc > DateTime.UtcNow.AddHours(-1))
                && listed[3].Holds == "Campaign: Beta",
            "The shared files and every campaign file are listed with their sizes"
        );

        SqliteConnection.ClearAllPools();
        var before = Snapshot(data.DataDirectory);
        var charted = await DownloadAsync(data, DataFileKind.ChartedSpace);
        var core = await DownloadAsync(data, DataFileKind.CoreData);
        var beta = await DownloadAsync(data, DataFileKind.Campaign, 2);
        Check(
            Query(charted, "SELECT \"Name\" FROM \"Systems\"").SequenceEqual(["Regina"])
                && Query(core, "SELECT COUNT(*) FROM \"CoverProtections\"").Single() == "21"
                && Query(beta, "SELECT \"Name\" FROM \"Campaigns\"").SequenceEqual(["Beta"]),
            "A download is a readable copy of the file asked for"
        );
        SqliteConnection.ClearAllPools();
        var after = Snapshot(data.DataDirectory);
        Check(
            after.Count == before.Count
                && before.All(f => after.TryGetValue(f.Key, out var b) && b.SequenceEqual(f.Value)),
            "Downloading leaves every data file unchanged and leaves no copy behind"
        );
        try
        {
            await transfer.OpenCopyAsync(DataFileKind.Campaign, 99);
            throw new Exception("A missing campaign was downloaded");
        }
        catch (ArgumentException) { }
    }

    private static async Task SharedFilesAsync()
    {
        await using var source = await TestData.CreateAsync("Away");
        await AddRegina(source);
        source.Core.Equipment.Add(
            new EquipmentItem
            {
                Kind = EquipmentKind.Weapon,
                Name = "Uploaded rifle",
                Tl = 8,
                Damage = "3D",
            }
        );
        await source.Core.SaveChangesAsync();
        var chartedBytes = await DownloadAsync(source, DataFileKind.ChartedSpace);
        var coreBytes = await DownloadAsync(source, DataFileKind.CoreData);

        await using var data = await TestData.CreateAsync("Home");
        var transfer = data.Get<DataFileTransfer>();
        var catalogue = data.Get<SystemDataProvider>();
        await catalogue.InitializeAsync();
        var reloads = 0;
        catalogue.Reloaded += () => reloads++;

        // Charted space: nothing changes until the upload is committed.
        var staged = await transfer.StageAsync(new MemoryStream(chartedBytes));
        Check(
            staged
                is {
                    Kind: DataFileKind.ChartedSpace,
                    ReplacesFileName: "charted-space.dat",
                    CampaignName: null,
                    ReplacesCampaignId: null
                }
                && staged
                    .Contents.Select(c => (c.Label, c.Count))
                    .SequenceEqual([("Sectors", 1), ("Subsectors", 0), ("Systems", 1)]),
            "An uploaded charted-space file is recognised and its contents counted"
        );
        await using (var scope = data.NewScope())
            Check(
                await scope
                    .ServiceProvider.GetRequiredService<ChartedSpaceDbContext>()
                    .Sectors.CountAsync() == 0
                    && catalogue.Catalogue.Systems.Length == 0,
                "A staged upload changes nothing"
            );
        Check(
            await transfer.CommitAsync(staged) == "charted-space.dat",
            "Committing names the file that was replaced"
        );
        await using (var scope = data.NewScope())
            Check(
                (
                    await scope
                        .ServiceProvider.GetRequiredService<ChartedSpaceDbContext>()
                        .Systems.SingleAsync()
                ).Name == "Regina"
                    && catalogue.Catalogue.Systems.Single().MainWorld.Name == "Regina"
                    && reloads == 1,
                "A committed charted-space file is in place and the shared catalogue is reloaded from it"
            );
        Check(
            TransferFiles(data).Length == 0
                && !File.Exists(data.Paths.ChartedSpacePath + ".replaced")
                && !File.Exists(data.Paths.ChartedSpacePath + "-journal"),
            "Nothing is left in the transfer folder or beside the replaced file"
        );

        // Core data, uploaded in write-ahead-log mode as an earlier build left its files.
        var walBytes = Altered(coreBytes, "PRAGMA journal_mode = WAL;");
        staged = await transfer.StageAsync(new MemoryStream(walBytes));
        Check(
            staged is { Kind: DataFileKind.CoreData, ReplacesFileName: "core-data.dat" }
                && staged
                    .Contents.Select(c => (c.Label, c.Count))
                    .SequenceEqual([
                        ("Supply Catalog items", 1),
                        ("Cover Protection entries", 21),
                        ("Animals and Creatures", 0),
                    ]),
            "An uploaded core-data file is recognised and its contents counted"
        );
        await transfer.CommitAsync(staged);
        await using (var scope = data.NewScope())
            Check(
                (await scope.ServiceProvider.GetRequiredService<EquipmentService>().ListAsync())
                    .Single()
                    .Name == "Uploaded rifle",
                "A committed core-data file is in place"
            );
        SqliteConnection.ClearAllPools();
        Check(
            !DataFileContext.UsesWriteAheadLog(data.Paths.CoreDataPath)
                && !File.Exists(data.Paths.CoreDataPath + "-wal")
                && !File.Exists(data.Paths.CoreDataPath + "-shm"),
            "An upload in write-ahead-log mode is switched to the rollback journal"
        );

        // An upload that is not committed is dropped.
        await using var blank = await TestData.CreateAsync();
        var empty = await DownloadAsync(blank, DataFileKind.CoreData);
        staged = await transfer.StageAsync(new MemoryStream(empty));
        Check(TransferFiles(data).Length > 0, "A staged upload waits in the transfer folder");
        transfer.Discard(staged);
        await using (var scope = data.NewScope())
            Check(
                TransferFiles(data).Length == 0
                    && (
                        await scope
                            .ServiceProvider.GetRequiredService<EquipmentService>()
                            .ListAsync()
                    ).Count == 1,
                "A discarded upload is removed and replaces nothing"
            );
        try
        {
            await transfer.CommitAsync(staged);
            throw new Exception("A discarded upload was committed");
        }
        catch (ArgumentException) { }
        await using (var scope = data.NewScope())
            Check(
                (
                    await scope.ServiceProvider.GetRequiredService<EquipmentService>().ListAsync()
                ).Count == 1,
                "Committing a discarded upload leaves the file as it was"
            );
    }

    private static async Task CampaignFilesAsync()
    {
        await using var source = await TestData.CreateAsync("Alpha");
        var sourceCharacters = source.Get<CharacterService>();
        await sourceCharacters.SaveAsync(new Character(0, 1, "", "Newcomer", "", "777777", 0));
        var alpha = await DownloadAsync(source, DataFileKind.Campaign, 1);

        await using var data = await TestData.CreateAsync("Home");
        var transfer = data.Get<DataFileTransfer>();
        var files = data.Files;
        var characters = data.Get<CharacterService>();
        await characters.SaveAsync(new Character(0, 1, "", "Resident", "", "777777", 0));

        // A campaign with a new name is added beside the others.
        var staged = await transfer.StageAsync(new MemoryStream(alpha));
        Check(
            staged
                is {
                    Kind: DataFileKind.Campaign,
                    CampaignName: "Alpha",
                    ReplacesCampaignId: null,
                    ReplacesFileName: null
                }
                && staged.Contents.Single(c => c.Label == "Travellers").Count == 1
                && files.List().Count == 1,
            "An uploaded campaign with a new name is recognised as an addition"
        );
        Check(
            await transfer.CommitAsync(staged) == "alpha.dat",
            "An added campaign's file is named after the campaign"
        );
        var listed = files.List();
        var added = listed.Single(f => f.Name == "Alpha");
        Check(
            listed.Count == 2
                && added is { Id: 2, IsActive: false }
                && listed.Single(f => f.Name == "Home") is { Id: 1, IsActive: true },
            "An added campaign whose ID is taken gets a new one, and the active campaign stays active"
        );
        Check(
            (await characters.ListAsync(2)).Single() is { Name: "Newcomer", CampaignId: 2 }
                && (await characters.ListAsync(1)).Single().Name == "Resident"
                && await characters.SaveAsync(new Character(0, 2, "", "Later", "", "777777", 0))
                    == 2 * CampaignDatabases.IdRange + 1,
            "An added campaign keeps its rows under its new ID and numbers new rows from its own range"
        );

        // A campaign with the name of one that is here replaces it, keeping its ID and active flag.
        await sourceCharacters.SaveAsync(new Character(0, 1, "", "Second", "", "777777", 0));
        alpha = await DownloadAsync(source, DataFileKind.Campaign, 1);
        files.Activate(2);
        staged = await transfer.StageAsync(new MemoryStream(alpha));
        Check(
            staged
                is { CampaignName: "Alpha", ReplacesCampaignId: 2, ReplacesFileName: "alpha.dat" }
                && (await characters.ListAsync(2)).Count == 2,
            "An uploaded campaign with an existing name is recognised as a replacement"
        );
        await transfer.CommitAsync(staged);
        listed = files.List();
        var names = (await characters.ListAsync(2)).Select(c => c.Name).Order().ToArray();
        Check(
            listed.Count == 2
                && listed.Single(f => f.Name == "Alpha") is { Id: 2, IsActive: true }
                && !listed.Single(f => f.Name == "Home").IsActive
                && names.SequenceEqual(["Newcomer", "Second"])
                && (await characters.ListAsync(2)).All(c => c.CampaignId == 2)
                && !File.Exists(added.Path + ".replaced"),
            "A replacement takes over the campaign's ID, file and active flag, with the uploaded rows"
        );

        // The answer the GM gave no longer fits when the campaigns change before the commit.
        await using var other = await TestData.CreateAsync("Gamma");
        await other
            .Get<CharacterService>()
            .SaveAsync(new Character(0, 1, "", "Stranger", "", "777777", 0));
        var gamma = await DownloadAsync(other, DataFileKind.Campaign, 1);
        staged = await transfer.StageAsync(new MemoryStream(gamma));
        var created = files.Create("Gamma", active: false);
        try
        {
            await transfer.CommitAsync(staged);
            throw new Exception("An addition replaced a campaign created after it was checked");
        }
        catch (ArgumentException) { }
        Check(
            files.List().Count == 3
                && (await characters.ListAsync(created.Id)).Count == 0
                && TransferFiles(data).Length == 0,
            "A campaign created after the upload was checked is not replaced without asking"
        );

        // With no campaigns at all, the uploaded one becomes the active campaign and keeps its ID.
        await using var bare = await TestData.CreateAsync();
        var only = bare.Get<DataFileTransfer>();
        await only.CommitAsync(await only.StageAsync(new MemoryStream(gamma)));
        Check(
            bare.Files.List().Single() is { Id: 1, Name: "Gamma", IsActive: true }
                && (await bare.Get<CharacterService>().ListAsync(1)).Single().Name == "Stranger",
            "The only campaign, uploaded into an empty folder, is active"
        );
    }

    private static async Task RefusedUploadsAsync()
    {
        await using var data = await TestData.CreateAsync("Home");
        await AddRegina(data);
        var transfer = data.Get<DataFileTransfer>();
        var charted = await DownloadAsync(data, DataFileKind.ChartedSpace);
        var core = await DownloadAsync(data, DataFileKind.CoreData);
        var campaign = await DownloadAsync(data, DataFileKind.Campaign, 1);
        SqliteConnection.ClearAllPools();
        var before = Snapshot(data.DataDirectory);

        const string history =
            "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" TEXT NOT NULL PRIMARY KEY, \"ProductVersion\" TEXT NOT NULL);";
        var refused = new (string What, byte[] Bytes, long Limit)[]
        {
            ("An empty file", [], DataFileTransfer.MaxUploadBytes),
            (
                "A file that is not a database",
                "not a database, but longer than a header"u8.ToArray(),
                DataFileTransfer.MaxUploadBytes
            ),
            (
                "A database that is not a data file",
                Altered([], "CREATE TABLE Notes (Id INTEGER PRIMARY KEY);"),
                DataFileTransfer.MaxUploadBytes
            ),
            (
                "A data file with no migration history",
                Altered([], history),
                DataFileTransfer.MaxUploadBytes
            ),
            (
                "A sign-in accounts file",
                Altered(
                    [],
                    history
                        + "INSERT INTO \"__EFMigrationsHistory\" VALUES ('20261202010000_UserAuthBaseline', '10.0.0');"
                ),
                DataFileTransfer.MaxUploadBytes
            ),
            (
                "A file from a newer version",
                Altered(
                    core,
                    "INSERT INTO \"__EFMigrationsHistory\" VALUES ('29990101000000_Future', '10.0.0');"
                ),
                DataFileTransfer.MaxUploadBytes
            ),
            (
                "A file with a broken reference",
                Altered(
                    charted,
                    "PRAGMA foreign_keys = OFF; INSERT INTO \"Subsectors\" (\"SectorAbbreviation\", \"Letter\", \"Name\") VALUES ('Zzzz', 'D', 'Lost');"
                ),
                DataFileTransfer.MaxUploadBytes
            ),
            (
                "A campaign file with no campaign",
                Altered(campaign, "DELETE FROM \"Campaigns\";"),
                DataFileTransfer.MaxUploadBytes
            ),
            ("A cut-off file", charted[..(charted.Length / 2)], DataFileTransfer.MaxUploadBytes),
            ("A file over the size limit", core, core.Length - 1),
        };
        foreach (var (what, bytes, limit) in refused)
        {
            try
            {
                await transfer.StageAsync(new MemoryStream(bytes), limit);
                throw new Exception(what + " was accepted");
            }
            catch (ArgumentException) { }
            Check(TransferFiles(data).Length == 0, what + " is not kept");
        }
        try
        {
            await transfer.StageAsync(
                new MemoryStream(
                    Altered(
                        core,
                        "INSERT INTO \"__EFMigrationsHistory\" VALUES ('29990101000000_Future', '10.0.0');"
                    )
                )
            );
        }
        catch (ArgumentException ex)
        {
            Check(ex.Message.Contains("newer version"), "A newer file says why it was refused");
        }

        SqliteConnection.ClearAllPools();
        var after = Snapshot(data.DataDirectory);
        Check(
            after.Count == before.Count
                && before.All(f => after.TryGetValue(f.Key, out var b) && b.SequenceEqual(f.Value)),
            "Refused uploads leave every data file unchanged"
        );
        Check(
            DataFileTransfer.FormatSize(512) == "512 bytes"
                && DataFileTransfer.FormatSize(1536) == $"{1.5:0.#} KB"
                && DataFileTransfer.FormatSize(8 * 1024 * 1024) == "8 MB"
                && DataFileTransfer.FormatSize(DataFileTransfer.MaxUploadBytes) == "1 GB",
            "File sizes are shown in bytes, KB, MB or GB"
        );
    }

    private static async Task AddRegina(TestData data)
    {
        var sector = new SectorEntity
        {
            X = -4,
            Y = -1,
            Milieu = "M1105",
            Name = "Spinward Marches",
            Abbreviation = "Spin",
        };
        sector.Systems.Add(
            new SystemEntity
            {
                SubsectorLetter = "C",
                Hex = "1910",
                RelX = 19,
                RelY = 10,
                Name = "Regina",
                Uwp = "A788899-C",
                Pbg = "703",
                A = "ImDd",
            }
        );
        data.ChartedSpace.Sectors.Add(sector);
        await data.ChartedSpace.SaveChangesAsync();
    }

    private static async Task<byte[]> DownloadAsync(
        TestData data,
        DataFileKind kind,
        int? campaignId = null
    )
    {
        var copy = await data.Get<DataFileTransfer>().OpenCopyAsync(kind, campaignId);
        await using (copy.Stream)
        {
            using var buffer = new MemoryStream();
            await copy.Stream.CopyToAsync(buffer);
            return buffer.ToArray();
        }
    }

    /// <summary>The file names in the transfer folder, staged uploads and download copies alike.</summary>
    private static string[] TransferFiles(TestData data) =>
        Directory.Exists(data.Paths.TransferDirectory)
            ? Directory.GetFiles(data.Paths.TransferDirectory, "*", SearchOption.AllDirectories)
            : [];

    private static Dictionary<string, byte[]> Snapshot(string directory) =>
        Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, File.ReadAllBytes);

    /// <summary>The first column of a query against a database held in memory as bytes.</summary>
    private static List<string> Query(byte[] database, string sql)
    {
        var rows = new List<string>();
        WithFile(
            database,
            connection =>
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                using var reader = command.ExecuteReader();
                while (reader.Read())
                    rows.Add(reader.GetValue(0).ToString() ?? "");
            }
        );
        return rows;
    }

    /// <summary>A database after a statement has run against it. Empty bytes start a new one.</summary>
    private static byte[] Altered(byte[] database, string sql) =>
        WithFile(
            database,
            connection =>
            {
                using var command = connection.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
        );

    private static byte[] WithFile(byte[] database, Action<SqliteConnection> action)
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "mtu-checks-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "file.dat");
        try
        {
            if (database.Length > 0)
                File.WriteAllBytes(path, database);
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Pooling = false,
            }.ToString();
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                action(connection);
            }
            return File.ReadAllBytes(path);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
