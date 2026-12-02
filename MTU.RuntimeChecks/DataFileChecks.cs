using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

/// <summary>The split data files: campaign file names, creating, renaming, activating and deleting
/// campaign files, their ID ranges, and the one-time move out of the legacy mtu.dat.</summary>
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
        await LegacyMigrationAsync();
        await ReadOnlyFilesAsync();
        await FailedLegacyMigrationAsync();
        Console.WriteLine(
            "Data file names, campaign files, ID ranges, the default campaign, the legacy mtu.dat migration and rollback, and read-only access passed."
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
            var paths = new MtuDataPaths(directory, Path.Combine(directory, "none", "mtu.dat"));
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

    private static async Task LegacyMigrationAsync()
    {
        var directory = TempDirectory();
        try
        {
            var paths = new MtuDataPaths(
                Path.Combine(directory, "data"),
                Path.Combine(directory, "legacy", "mtu.dat")
            );
            CreateLegacy(paths.LegacyDatabasePath, LegacyRows);
            var legacyBytes = await File.ReadAllBytesAsync(paths.LegacyDatabasePath);
            Check(LegacyDataMigration.IsDue(paths), "The migration is due with only mtu.dat");
            await using (var provider = Services(paths))
            {
                provider.MigrateMtuDatabase();
                var files = provider.GetRequiredService<CampaignDatabases>();
                var campaigns = files.List();
                Check(
                    campaigns
                        .Select(c => (c.Id, c.Name, Path.GetFileName(c.Path)))
                        .Order()
                        .SequenceEqual([
                            (1, "Alpha", "alpha.dat"),
                            (2, "Alpha!", "alpha-1.dat"),
                            (3, "Beta", "beta.dat"),
                        ])
                        && campaigns.Single(c => c.IsActive).Id == 3,
                    "Every legacy campaign gets its own file, keeping its ID and active flag"
                );
                Check(
                    !Directory.Exists(Path.Combine(paths.DataDirectory, ".migration")),
                    "The staging folder is removed"
                );

                using var scope = provider.CreateScope();
                var services = scope.ServiceProvider;
                var charted = services.GetRequiredService<ChartedSpaceDbContext>();
                Check(
                    await charted.Sectors.CountAsync() == 1
                        && (await charted.Systems.SingleAsync()).Name == "Regina"
                        && await charted.Subsectors.CountAsync() == 1
                        && await charted.Allegiances.CountAsync() == 1
                        && await charted.Borders.CountAsync() == 1
                        && await charted.Routes.CountAsync() == 1
                        && await charted.SectorRefreshState.CountAsync() == 1,
                    "Charted space is copied to charted-space.dat"
                );

                var core = services.GetRequiredService<CoreDataDbContext>();
                Check(
                    (await core.Equipment.SingleAsync()) is { Id: 7, Name: "Legacy rifle" }
                        && (await core.CoverProtections.SingleAsync())
                            is { Name: "Legacy wall", Protection: 9 },
                    "Equipment and Cover Protection are copied to core-data.dat, replacing the seeded cover"
                );
                var animal = (
                    await services.GetRequiredService<AnimalService>().ListAsync()
                ).Single();
                Check(
                    animal
                        is {
                            Id: 30,
                            Name: "Grazer",
                            Hits: 12,
                            Speed: 9,
                            Description: "Animal notes",
                            Behaviour: "Grazer",
                        }
                        && animal.Skills!.Single() is { Name: "Recon", Level: 1 }
                        && animal.NaturalAttacks.Single().Name == "Horns"
                        && animal.InjuryTolerances!.Single() == (InjuryTolerance)5
                        && animal.TokenImage is { Length: 8 },
                    "Animals, their skills, attacks, tolerance and token become shared core data"
                );

                var characters = services.GetRequiredService<CharacterService>();
                var traveller = (await characters.ListAsync(1)).Single();
                Check(
                    traveller is { Id: 10, Name: "Kira" }
                        && traveller.Skills!.Single().Name == "Pilot"
                        && traveller.Career!.Single().Service == "Navy"
                        && traveller.InjuryTolerances!.Single() == (InjuryTolerance)3
                        && traveller.Equipment!.Single().Id == 7,
                    "A Traveller keeps its skills, career, tolerance and equipment"
                );
                Check(
                    (await services.GetRequiredService<NpcService>().ListAsync(1)).Single()
                        is { Occupation: "Fixer", Character.Id: 11 },
                    "Patrons and Enemies keep their profiles"
                );
                Check(
                    (await characters.ListAsync(3)).Single().Name == "Beta traveller"
                        && (await characters.ListAsync(2)).Count == 0,
                    "Each campaign file holds only its own characters"
                );
                var roster = await services
                    .GetRequiredService<SceneService>()
                    .CombatantsAsync(1, 40);
                Check(
                    roster.Count == 3
                        && roster.Single(e => e.IsAnimal) is { CharacterId: 30, Name: "Grazer" }
                        && roster.Single(e => !e.IsAnimal && !e.IsNpc) is { Column: 2, Row: 3 },
                    "Scene tokens are copied, and animal tokens point at the shared animal"
                );
                var ship = (
                    await services.GetRequiredService<StarshipService>().ListAsync(1)
                ).Single();
                Check(
                    ship is { Name: "Beowulf", Equipped: true } && ship.Systems.Count == 1,
                    "Starships and their systems are copied"
                );
                foreach (var campaign in campaigns)
                {
                    await using var db = files.Open(campaign.Id);
                    Check(
                        await db.TradeMarkets.CountAsync() == 1
                            && await db.TransportMarkets.CountAsync() == 1,
                        "Every campaign gets its own copy of the saved markets"
                    );
                }
                Check(
                    await characters.SaveAsync(new Character(0, 1, "", "New", "", "777777", 0))
                        == CampaignDatabases.IdRange + 1,
                    "New rows after the migration use the campaign's ID range"
                );
            }
            Check(
                (await File.ReadAllBytesAsync(paths.LegacyDatabasePath)).SequenceEqual(legacyBytes),
                "The legacy file is left unchanged"
            );
            Check(!LegacyDataMigration.IsDue(paths), "The migration runs only once");

            // Deleting charted-space.dat to re-import sectors must not copy the old file again.
            SqliteConnection.ClearAllPools();
            File.Delete(paths.ChartedSpacePath);
            Check(
                !LegacyDataMigration.IsDue(paths),
                "The migration is not repeated over existing core and campaign files"
            );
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
            var paths = new MtuDataPaths(directory, Path.Combine(directory, "none", "mtu.dat"));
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

    private static async Task FailedLegacyMigrationAsync()
    {
        // A legacy file at an older schema version is refused.
        await ExpectFailureAsync(
            path =>
                CreateLegacy(path, LegacyRows, history: "20261122040000_InjuryToleranceRecords"),
            "A legacy file at an older schema version"
        );
        // A row that refers to a missing row fails the foreign-key check. (Campaign rows are copied
        // by their owner, so orphans there are left behind; charted space is copied whole.)
        await ExpectFailureAsync(
            path =>
                CreateLegacy(
                    path,
                    "PRAGMA foreign_keys = OFF;"
                        + LegacyRows
                        + """
                        INSERT INTO Subsectors (Id, SectorId, Letter, Name) VALUES (99, 9999, 'D', 'Lost');
                        """
                ),
            "A legacy file with a broken reference"
        );
    }

    private static async Task ExpectFailureAsync(Action<string> createLegacy, string what)
    {
        var directory = TempDirectory();
        try
        {
            var paths = new MtuDataPaths(
                Path.Combine(directory, "data"),
                Path.Combine(directory, "legacy", "mtu.dat")
            );
            createLegacy(paths.LegacyDatabasePath);
            await using var provider = Services(paths);
            var failed = false;
            try
            {
                provider.MigrateMtuDatabase();
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            SqliteConnection.ClearAllPools();
            Check(failed, what + " stops startup");
            Check(
                Directory
                    .EnumerateFiles(paths.DataDirectory, "*", SearchOption.AllDirectories)
                    .Count() == 0
                    && File.Exists(paths.LegacyDatabasePath),
                what + " leaves no new files behind and keeps mtu.dat"
            );
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>Rows for every kind of legacy data: two campaigns with the same slug and a third,
    /// active one.</summary>
    private const string LegacyRows = """
        INSERT INTO Campaigns (Id, Name, Day, Year, LocationSectorId, LocationHex, IsActive) VALUES
            (1, 'Alpha', 10, 1105, 1, '1910', 0), (2, 'Alpha!', 1, 1105, NULL, NULL, 0), (3, 'Beta', 1, 1106, NULL, NULL, 1);
        INSERT INTO Sectors (Id, X, Y, Milieu, Name, Stylesheet) VALUES (1, -4, -1, 'M1105', 'Spinward Marches', NULL);
        INSERT INTO SectorNames (Id, SectorId, Text) VALUES (1, 1, 'Spinward Marches');
        INSERT INTO Subsectors (Id, SectorId, Letter, Name) VALUES (1, 1, 'C', 'Regina');
        INSERT INTO Allegiances (Id, SectorId, Code, Name) VALUES (1, 1, 'ImDd', 'Third Imperium');
        INSERT INTO Borders (Id, SectorId, Path, RawJson) VALUES (1, 1, '1910', '{}');
        INSERT INTO Routes (Id, SectorId, Start, "End", StartOffsetX, StartOffsetY, EndOffsetX, EndOffsetY, RawJson) VALUES (1, 1, '1910', '1911', 0, 0, 0, 0, '{}');
        INSERT INTO Systems (Id, SectorId, SubsectorLetter, Hex, RelX, RelY, Name, Uwp, Remarks, Ix, Ex, Cx, N, B, Z, Pbg, W, A, Stellar)
            VALUES (1, 1, 'C', '1910', 19, 10, 'Regina', 'A788899-C', 'Ri', '', '', '', '', '', '', '703', '8', 'ImDd', 'F7 V');
        INSERT INTO SectorRefreshState (Id, LastRefreshUtc) VALUES (1, '2026-11-01T00:00:00Z');
        INSERT INTO Equipment (Id, Kind, Name, Protection, Tl, Rad, Kg, Cost, RequiredSkill, Range, Damage, Magazine, MagCost, Traits, Notes)
            VALUES (7, 1, 'Legacy rifle', 0, 8, 0, '4', '500', NULL, 100, '3D', '20', '10', '', '');
        INSERT INTO CoverProtections (Id, Name, Protection, Hits) VALUES (5, 'Legacy wall', 9, 40);
        INSERT INTO Characters (Id, CampaignId, Name, PlayerName, Race, Upp, NaturalDr, IsNpc, IsAnimal, Speed, Description, TokenImage) VALUES
            (10, 1, 'Kira', 'Paul', 'Human', '777777', 0, 0, 0, 6, '', NULL),
            (11, 1, 'Contact', '', 'Human', '777777', 0, 1, 0, 6, '', NULL),
            (12, 3, 'Beta traveller', '', '', '777777', 0, 0, 0, 6, '', NULL),
            (30, 1, 'Grazer', '', 'Animal', '', 0, 0, 1, 9, 'Character notes', X'89504E470D0A1A0A');
        INSERT INTO NPCs (CharacterId, Occupation, Gender, Quirks1, Quirks2, SkillLevel) VALUES (11, 'Fixer', '', '', '', 1);
        INSERT INTO CharacterSkills (Id, CharacterId, Name, Level) VALUES (1, 10, 'Pilot', 2), (2, 30, 'Recon', 1);
        INSERT INTO CareerTerms (Id, CharacterId, Sequence, Service, SurvivalCheck, AdvancementCheck, CommissionCheck, Notes) VALUES (1, 10, 1, 'Navy', 1, 0, 0, '');
        INSERT INTO CharacterInjuryTolerances (Id, CharacterId, Sequence, Tolerance) VALUES (1, 10, 1, 3), (2, 30, 1, 5);
        INSERT INTO CharacterEquipment (CharacterId, EquipmentId, Quantity, Equipped) VALUES (10, 7, 1, 1);
        INSERT INTO Animals (CharacterId, Hits, AnimalType, Behaviour, Traits, Description, Shared) VALUES (30, 12, 'Herbivore', 'Grazer', '', 'Animal notes', 0);
        INSERT INTO AnimalAttacks (Id, CharacterId, Name, Damage) VALUES (1, 30, 'Horns', '2D');
        INSERT INTO Scenes (Id, CampaignId, Name, Image, ContentType, GridSize, GridColour, GridOpacity, GridlineWidth, Revision)
            VALUES (40, 1, 'Hangar', X'00', 'image/png', 100, '#000000', 50, 2, 1);
        INSERT INTO SceneTokens (Id, SceneId, CharacterId, Name, InstanceNumber, IsVisible, "Column", "Row") VALUES
            (50, 40, 10, '', NULL, 1, 2, 3), (51, 40, 11, 'Contact', NULL, 1, NULL, NULL), (52, 40, 30, 'Grazer', NULL, 1, NULL, NULL);
        INSERT INTO Starships (Id, CampaignId, Name, TechLevel, Displacement, DamageTaken, PurchaseCost, MaintenanceCost, Crew, Equipped)
            VALUES (60, 1, 'Beowulf', 12, 200, 0, '37', '3000', 'Pilot', 1);
        INSERT INTO StarshipSystems (Id, StarshipId, Type, Sequence, Description, Displacement, Cost, PowerRequirement, Rating)
            VALUES (61, 60, 0, 1, 'Hull', '0', '10', '0', 0);
        INSERT INTO TradeMarkets (Id, SectorId, Hex, Mode, ResultJson) VALUES (70, 1, '1910', 'Broker', '{}');
        INSERT INTO TransportMarkets (Id, SectorId, Hex, Kind, ResultJson) VALUES (71, 1, '1910', 'Passengers', '{}');
        """;

    private static void CreateLegacy(
        string path,
        string rows,
        string history = LegacyDataMigration.FinalLegacyMigration
    )
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "LegacyMtuSchema.sql"))
                + $"INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('{history}', '10.0.0');"
                + rows;
            command.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
    }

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
