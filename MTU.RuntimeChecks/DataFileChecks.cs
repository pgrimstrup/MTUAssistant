using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

/// <summary>The split data files: campaign file names, creating, renaming, activating and deleting
/// campaign files, their ID ranges, and read-only access.</summary>
public static class DataFileChecks
{
    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    public static async Task RunAsync()
    {
        FileNames();
        await CampaignFilesAsync();
        await DefaultCampaignAsync();
        await ReadOnlyFilesAsync();
        Console.WriteLine(
            "Data file names, campaign files, ID ranges, the default campaign and read-only access passed."
        );
    }

    private static void FileNames()
    {
        Check(
            CampaignDatabases.Slug("Another Campaign!!") == "another-campaign"
                && CampaignDatabases.Slug("  Ça  va? ") == "ca-va"
                && CampaignDatabases.Slug("Ship's_Log 2") == "ships-log-2"
                && CampaignDatabases.Slug("!!!") == "campaign",
            "A slug is the lowercase name, hyphen-separated and alphanumeric"
        );
        var taken = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["another-campaign.dat"] = "Another Campaign!!",
        };
        Check(
            CampaignDatabases.FileName("Another Campaign", taken) == "another-campaign-1.dat"
                && CampaignDatabases.FileName("Another Campaign!!", taken)
                    == "another-campaign.dat",
            "A clashing name gets a numeric suffix, and an exact name match reuses its file"
        );
        taken["another-campaign-1.dat"] = "Another Campaign";
        Check(
            CampaignDatabases.FileName("Another  Campaign", taken) == "another-campaign-2.dat",
            "Suffixes count up past the ones taken"
        );
    }

    private static async Task CampaignFilesAsync()
    {
        await using var data = await TestData.CreateAsync();
        var files = data.Files;
        string FileOf(int id) => Path.GetFileName(files.Find(id)!.Path);
        var first = files.Create("Another Campaign!!");
        var second = files.Create("Another Campaign");
        Check(
            FileOf(first.Id) == "another-campaign.dat"
                && FileOf(second.Id) == "another-campaign-1.dat",
            "Campaign files are named after the campaign, with a suffix on a clash"
        );
        Check(
            files.List().Single(f => f.IsActive).Id == second.Id,
            "A new campaign is the active one, and only one is active"
        );
        var replaced = files.Create("Another Campaign!!");
        Check(
            files.List().Count == 2
                && FileOf(replaced.Id) == "another-campaign.dat"
                && files.Find(first.Id) is null,
            "Creating a campaign with exactly the same name overwrites its file"
        );

        // Each file has its own ID range, so a row's ID names one row in every campaign.
        var characters = data.Get<CharacterService>();
        var inSecond = await characters.SaveAsync(
            new Character(0, second.Id, "", "Second", "", "777777", 0)
        );
        var inReplaced = await characters.SaveAsync(
            new Character(0, replaced.Id, "", "Replaced", "", "777777", 0)
        );
        Check(
            inSecond == second.Id * CampaignDatabases.IdRange + 1
                && inReplaced == replaced.Id * CampaignDatabases.IdRange + 1,
            "New rows in a campaign file are numbered from the campaign's own range"
        );

        // Renaming renames the file and keeps the data.
        var campaigns = data.Get<CampaignService>();
        var oldPath = files.Find(second.Id)!.Path;
        await campaigns.SaveAsync(
            (await campaigns.ListAsync()).Single(c => c.Id == second.Id) with
            {
                Name = "Ship's Log",
            }
        );
        Check(
            FileOf(second.Id) == "ships-log.dat"
                && !File.Exists(oldPath)
                && (await characters.ListAsync(second.Id)).Single().Id == inSecond,
            "Renaming a campaign renames its file and keeps its data"
        );
        await campaigns.SaveAsync(
            (await campaigns.ListAsync()).Single(c => c.Id == second.Id) with
            {
                Name = "SHIP's log",
            }
        );
        Check(
            FileOf(second.Id) == "ships-log.dat"
                && (await campaigns.ListAsync()).Single(c => c.Id == second.Id).Name
                    == "SHIP's log",
            "A rename to the same slug keeps the file"
        );
        try
        {
            await campaigns.SaveAsync(
                (await campaigns.ListAsync()).Single(c => c.Id == second.Id) with
                {
                    Name = "Another Campaign!!",
                }
            );
            throw new Exception("Duplicate campaign name accepted");
        }
        catch (ArgumentException) { }

        // Activating and deleting.
        await campaigns.ActivateAsync(replaced.Id);
        Check(
            (await campaigns.ListAsync()).Single(c => c.IsActive).Id == replaced.Id,
            "Activating a campaign clears the others"
        );
        var replacedPath = files.Find(replaced.Id)!.Path;
        await campaigns.DeleteAsync(replaced.Id);
        Check(
            !File.Exists(replacedPath)
                && (await campaigns.ListAsync()).Single() is { IsActive: true } left
                && left.Id == second.Id,
            "Deleting the active campaign deletes its file and activates another"
        );

        // A campaign file copied in from elsewhere with a clashing ID gets a new one.
        var copyPath = Path.Combine(data.Paths.CampaignsDirectory, "copied.dat");
        SqliteConnection.ClearAllPools();
        File.Copy(files.Find(second.Id)!.Path, copyPath);
        var listed = files.List();
        var copy = listed.Single(f => f.Path == copyPath);
        Check(
            listed.Count == 2 && copy.Id != second.Id && !copy.IsActive,
            "A copied file with a clashing ID is renumbered and is not active"
        );
        Check(
            (await characters.ListAsync(copy.Id)).Single().CampaignId == copy.Id
                && (await characters.ListAsync(second.Id)).Single().Id == inSecond,
            "Renumbering moves the copy's rows to its new ID and leaves the original alone"
        );

        // A file that is not a campaign file is left alone.
        await File.WriteAllTextAsync(
            Path.Combine(data.Paths.CampaignsDirectory, "notes.dat"),
            "not a database"
        );
        Check(files.List().Count == 2, "Files that are not campaign files are ignored");
    }

    private static async Task DefaultCampaignAsync()
    {
        var directory = TempDirectory();
        try
        {
            var paths = new MtuDataPaths(directory);
            await using (var provider = Services(paths))
            {
                provider.MigrateMtuDatabase();
                var campaigns = provider.GetRequiredService<CampaignDatabases>().List();
                Check(
                    campaigns.Single()
                        is { Name: ServiceCollectionExtensions.DefaultCampaignName, IsActive: true }
                        && File.Exists(paths.ChartedSpacePath)
                        && File.Exists(paths.CoreDataPath)
                        && Path.GetFileName(campaigns.Single().Path) == "default-campaign.dat",
                    "A first start creates the data files and a Default Campaign"
                );
                using var scope = provider.CreateScope();
                Check(
                    await scope
                        .ServiceProvider.GetRequiredService<CoreDataDbContext>()
                        .CoverProtections.CountAsync() == 21,
                    "A new core-data file is seeded with the Cover Protection values"
                );
                var campaignId = campaigns.Single().Id;
                await using var db = provider
                    .GetRequiredService<CampaignDatabases>()
                    .Open(campaignId);
                Check(
                    !await db.Characters.AnyAsync()
                        && !await db.Scenes.AnyAsync()
                        && !await db.TradeMarkets.AnyAsync(),
                    "A new campaign file holds no seeded data"
                );
            }
            await using (var provider = Services(paths))
            {
                provider.MigrateMtuDatabase();
                Check(
                    provider.GetRequiredService<CampaignDatabases>().List().Count == 1,
                    "Later starts do not add another Default Campaign"
                );
            }
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>Files are opened read-only unless something is written, so starting up and
    /// reading leave every file byte for byte as it was.</summary>
    private static async Task ReadOnlyFilesAsync()
    {
        var directory = TempDirectory();
        try
        {
            var paths = new MtuDataPaths(directory);
            int campaignId;
            await using (var provider = Services(paths))
            {
                provider.MigrateMtuDatabase();
                campaignId = provider.GetRequiredService<CampaignDatabases>().List().Single().Id;
                using var scope = provider.CreateScope();
                await scope
                    .ServiceProvider.GetRequiredService<CharacterService>()
                    .SaveAsync(new Character(0, campaignId, "", "Reader", "", "777777", 0));
            }
            SqliteConnection.ClearAllPools();
            Check(
                Directory.EnumerateFiles(directory, "*.dat", SearchOption.AllDirectories).Count()
                    == 3
                    && Directory
                        .EnumerateFiles(directory, "*.dat", SearchOption.AllDirectories)
                        .All(f => !DataFileContext.UsesWriteAheadLog(f)),
                "Data files use the rollback journal, not write-ahead logging"
            );

            var before = Snapshot(directory);
            await using (var provider = Services(paths))
            {
                // A restart, then a read of everything.
                provider.MigrateMtuDatabase();
                using var scope = provider.CreateScope();
                var services = scope.ServiceProvider;
                Check(
                    (await services.GetRequiredService<CampaignService>().ListAsync()).Count == 1
                        && (
                            await services
                                .GetRequiredService<CharacterService>()
                                .ListAsync(campaignId)
                        )
                            .Single()
                            .Name == "Reader"
                        && (
                            await services.GetRequiredService<SceneService>().ListAsync(campaignId)
                        ).Count == 0
                        && (
                            await services
                                .GetRequiredService<StarshipService>()
                                .ListAsync(campaignId)
                        ).Count == 0
                        && (await services.GetRequiredService<EquipmentService>().ListAsync()).Count
                            == 0
                        && (
                            await services.GetRequiredService<CoverProtectionService>().ListAsync()
                        ).Count == 21
                        && (await services.GetRequiredService<AnimalService>().ListAsync()).Count
                            == 0
                        && await services
                            .GetRequiredService<ChartedSpaceDbContext>()
                            .Sectors.CountAsync() == 0,
                    "Every file can be read through its read-only connection"
                );
                await using var db = provider
                    .GetRequiredService<CampaignDatabases>()
                    .Open(campaignId);
                Check(
                    await RefusedAsync(db),
                    "A write outside a write scope is refused by the read-only connection"
                );
            }
            SqliteConnection.ClearAllPools();
            var after = Snapshot(directory);
            Check(
                after.Count == before.Count
                    && before.All(f =>
                        after.TryGetValue(f.Key, out var bytes) && bytes.SequenceEqual(f.Value)
                    ),
                "Starting up and reading leave every data file unchanged, with no journal files beside them"
            );

            // Writing still works, and the context goes back to reading read-only.
            await using (var provider = Services(paths))
            {
                await using var db = provider
                    .GetRequiredService<CampaignDatabases>()
                    .Open(campaignId);
                var campaign = await db.Campaigns.SingleAsync();
                campaign.Day = 3;
                await db.SaveChangesAsync();
                Check(
                    !db.IsWriting && await RefusedAsync(db),
                    "After saving, a context reads through a read-only connection again"
                );
                await using (var transaction = await db.BeginWriteTransactionAsync())
                {
                    await db.Database.ExecuteSqlRawAsync("UPDATE Campaigns SET Day = 4");
                    await transaction.CommitAsync();
                }
                Check(
                    !db.IsWriting
                        && await RefusedAsync(db)
                        && (await db.Campaigns.AsNoTracking().SingleAsync()).Day == 4,
                    "A write transaction writes, then the context reads read-only again"
                );
            }

            // A file left in write-ahead-log mode, as an earlier build created them, is switched
            // to the rollback journal at startup.
            SqliteConnection.ClearAllPools();
            using (
                var connection = new SqliteConnection(
                    MtuDataPaths.ConnectionString(paths.CoreDataPath)
                )
            )
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA journal_mode = WAL;";
                command.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();
            Check(
                DataFileContext.UsesWriteAheadLog(paths.CoreDataPath),
                "The test file is in WAL mode"
            );
            await using (var provider = Services(paths))
                provider.MigrateMtuDatabase();
            SqliteConnection.ClearAllPools();
            Check(
                !DataFileContext.UsesWriteAheadLog(paths.CoreDataPath)
                    && !File.Exists(paths.CoreDataPath + "-wal")
                    && !File.Exists(paths.CoreDataPath + "-shm"),
                "A file in write-ahead-log mode is switched to the rollback journal at startup"
            );
        }
        finally
        {
            Delete(directory);
        }
    }

    private static async Task<bool> RefusedAsync(CampaignDbContext db)
    {
        try
        {
            await db.Database.ExecuteSqlRawAsync("UPDATE Campaigns SET Day = Day");
            return false;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 8)
        {
            // SQLITE_READONLY
            return true;
        }
    }

    private static Dictionary<string, byte[]> Snapshot(string directory) =>
        Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, File.ReadAllBytes);

    private static ServiceProvider Services(MtuDataPaths paths)
    {
        var services = new ServiceCollection();
        services.AddMtuDatabase(paths);
        return services.BuildServiceProvider();
    }

    private static string TempDirectory() =>
        Path.Combine(Path.GetTempPath(), "mtu-checks-" + Guid.NewGuid().ToString("N"));

    private static void Delete(string directory)
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
