using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MTU.Core;
using MTU.Core.Data;

/// <summary>Campaign data names sectors by abbreviation. These checks cover the migration that
/// converts the sector IDs an older campaign file stores, at startup and on upload.</summary>
public static class SectorKeyChecks
{
    private const string Baseline = "20261202010000_CampaignBaseline";

    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    public static async Task RunAsync()
    {
        await ConvertedAtStartupAsync();
        await ConvertedOnUploadAsync();
        await WithoutSectorDataAsync();
        Console.WriteLine(
            "Sector IDs in older campaign files converted to abbreviations at startup and on upload, unknown sectors cleared, and files kept as they were without sector data passed."
        );
    }

    private static async Task ConvertedAtStartupAsync()
    {
        await using var data = await TestData.CreateAsync();
        await AddSectorsAsync(data);
        var path = Path.Combine(data.Paths.CampaignsDirectory, "old.dat");
        CreateOldCampaign(path, OldRows(1, "Old", "7, '1910'"));
        var lostPath = Path.Combine(data.Paths.CampaignsDirectory, "lost.dat");
        CreateOldCampaign(
            lostPath,
            """
            INSERT INTO Campaigns (Id, Name, Day, Year, LocationSectorId, LocationHex, IsActive)
                VALUES (2, 'Lost', 1, 1105, 99, '0101', 0);
            """
        );

        var files = data.Files.List();
        Check(
            files.Single(f => f.Name == "Old") is { LocationSector: "Spin", LocationHex: "1910" },
            "A campaign's location keeps its world, named by sector abbreviation"
        );
        Check(
            files.Single(f => f.Name == "Lost") is { LocationSector: null, LocationHex: null },
            "A location in a sector that is not loaded is cleared"
        );

        var old = data.Campaign(1);
        var trade = await old.TradeMarkets.AsNoTracking().ToListAsync();
        Check(
            trade.Single() is { Sector: "Spin", Hex: "1910", Mode: "Broker", ResultJson: "{}" },
            "Saved trade markets keep their world; those of sectors with no kept ID are dropped"
        );
        var transport = await old
            .TransportMarkets.AsNoTracking()
            .OrderBy(m => m.Hex)
            .ThenBy(m => m.Kind)
            .ToListAsync();
        Check(
            transport
                .Select(m => (m.Sector, m.Hex, m.Kind))
                .SequenceEqual([
                    ("Spin", "1910", "Freight"),
                    ("Spin", "1910", "Passengers"),
                    ("Spin", "1911", "Passengers"),
                ]),
            "Saved transport markets keep their world"
        );
        using (var passengers = JsonDocument.Parse(transport[1].ResultJson))
        using (var freight = JsonDocument.Parse(transport[0].ResultJson))
        {
            Check(
                passengers.RootElement.GetProperty("DestinationSector").GetString() == "Dene"
                    && passengers.RootElement.GetProperty("DestinationHex").GetString() == "0101"
                    && passengers.RootElement.GetProperty("Distance").GetInt32() == 3
                    && !passengers.RootElement.TryGetProperty("DestinationSectorId", out _),
                "A saved route's destination sector becomes its abbreviation, and the rest is kept"
            );
            Check(
                freight.RootElement.GetProperty("DestinationSector").ValueKind == JsonValueKind.Null
                    && !freight.RootElement.TryGetProperty("DestinationSectorId", out _),
                "A saved route to an unknown sector loses its destination sector"
            );
        }
        Check(
            transport[2].ResultJson == "{}",
            "A saved result without a destination is left as it was"
        );
        var loaded = await data.Get<PassengerMarketService>().GetAsync(1, "Spin", "1910");
        Check(
            loaded is { DestinationSector: "Dene", DestinationHex: "0101", Distance: 3 },
            "A converted passenger result is read by sector abbreviation"
        );
        Check(
            Scalar(path, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'SectorKeyMap'") == 0
                && Scalar(
                    path,
                    "SELECT COUNT(*) FROM pragma_table_info('Campaigns') WHERE name = 'LocationSectorId'"
                ) == 0
                && !DataFileContext.UsesWriteAheadLog(path),
            "The sector map is removed after the conversion, with the old column"
        );

        // A campaign made now names its sector the same way.
        var campaigns = data.Get<CampaignService>();
        await campaigns.SaveAsync(new Campaign(0, "New", 1, 1105, "Dene", "0101", false));
        Check(
            (await campaigns.ListAsync()).Single(c => c.Name == "New")
                is { LocationSector: "Dene", LocationHex: "0101" },
            "A new campaign stores its location by sector abbreviation"
        );
    }

    private static async Task ConvertedOnUploadAsync()
    {
        await using var data = await TestData.CreateAsync();
        await AddSectorsAsync(data);
        var path = Path.Combine(data.DataDirectory, "elsewhere", "backup.dat");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        CreateOldCampaign(path, OldRows(1, "Backup", "9, '0101'"));
        var transfer = data.Get<DataFileTransfer>();
        var staged = await transfer.StageAsync(
            new MemoryStream(await File.ReadAllBytesAsync(path))
        );
        await transfer.CommitAsync(staged);
        var file = data.Files.List().Single();
        await using var db = data.Files.Open(file.Id);
        Check(
            file is { Name: "Backup", LocationSector: "Dene", LocationHex: "0101" }
                && (await db.TradeMarkets.AsNoTracking().SingleAsync()).Sector == "Spin",
            "An uploaded campaign file from before the change is converted"
        );
    }

    private static async Task WithoutSectorDataAsync()
    {
        await using var data = await TestData.CreateAsync();
        var path = Path.Combine(data.Paths.CampaignsDirectory, "old.dat");
        CreateOldCampaign(path, OldRows(1, "Old", "7, '1910'"));
        var emptyPath = Path.Combine(data.Paths.CampaignsDirectory, "empty.dat");
        CreateOldCampaign(
            emptyPath,
            """
            INSERT INTO Campaigns (Id, Name, Day, Year, LocationSectorId, LocationHex, IsActive)
                VALUES (2, 'Empty', 1, 1105, NULL, NULL, 0);
            """
        );
        var before = await File.ReadAllBytesAsync(path);
        Check(
            data.Files.List().Single().Name == "Empty",
            "With no sector data, a campaign file without world references is still converted"
        );
        SqliteConnection.ClearAllPools();
        Check(
            (await File.ReadAllBytesAsync(path)).SequenceEqual(before),
            "With no sector data, a campaign file with world references is left exactly as it was"
        );
        var transfer = data.Get<DataFileTransfer>();
        try
        {
            await transfer.StageAsync(new MemoryStream(before));
            throw new Exception("An older campaign file was uploaded without sector data");
        }
        catch (ArgumentException ex)
        {
            Check(
                ex.Message.Contains(MtuDataPaths.ChartedSpaceFileName),
                "The refusal says that the sector data is needed first"
            );
        }

        // Sectors downloaded since have no old IDs, so they cannot name the worlds either.
        data.ChartedSpace.Sectors.Add(
            new SectorEntity
            {
                X = 0,
                Y = 0,
                Milieu = TravellerMapRefreshWorker.Milieu,
                Name = "Core",
                Abbreviation = "Core",
            }
        );
        await data.ChartedSpace.SaveChangesAsync();
        Check(
            data.Files.List().Single().Name == "Empty",
            "Sector data without old sector IDs does not convert a campaign file"
        );
        SqliteConnection.ClearAllPools();
        Check(
            (await File.ReadAllBytesAsync(path)).SequenceEqual(before),
            "The campaign file is still exactly as it was"
        );

        // Once the sector data it was used with is there, the file that was left alone is converted.
        await AddSectorsAsync(data);
        Check(
            data.Files.List().Single(f => f.Name == "Old")
                is { LocationSector: "Spin", LocationHex: "1910" },
            "The file is converted once the sector data is loaded"
        );
    }

    /// <summary>Sectors Spin and Dene, with the IDs (7 and 9) that charted-space.dat kept for them
    /// when its sectors were re-keyed by abbreviation. It kept none for the sectors it dropped.</summary>
    private static async Task AddSectorsAsync(TestData data)
    {
        SectorEntity Sector(int x, string name, string abbreviation) =>
            new()
            {
                X = x,
                Y = -1,
                Milieu = TravellerMapRefreshWorker.Milieu,
                Name = name,
                Abbreviation = abbreviation,
            };
        var db = data.ChartedSpace;
        db.Sectors.AddRange(Sector(-4, "Spinward Marches", "Spin"), Sector(-3, "Deneb", "Dene"));
        db.LegacySectorIds.AddRange(
            new LegacySectorIdEntity { Id = 7, Abbreviation = "Spin" },
            new LegacySectorIdEntity { Id = 9, Abbreviation = "Dene" }
        );
        await db.SaveChangesAsync();
    }

    /// <summary>A campaign with a location, and markets in sector 7 (known) and in 11, 12 and 99,
    /// which charted-space.dat has no ID for.</summary>
    private static string OldRows(int id, string name, string location) =>
        $$"""
            INSERT INTO Campaigns (Id, Name, Day, Year, LocationSectorId, LocationHex, IsActive)
                VALUES ({{id}}, '{{name}}', 10, 1105, {{location}}, 1);
            INSERT INTO TradeMarkets (SectorId, Hex, Mode, ResultJson) VALUES
                (7, '1910', 'Broker', '{}'), (11, '1910', 'Sale:Broker', '{}'),
                (12, '0101', 'Broker', '{}'), (99, '0101', 'Broker', '{}');
            INSERT INTO TransportMarkets (SectorId, Hex, Kind, ResultJson) VALUES
                (7, '1910', 'Passengers', '{"Effect":2,"Steward":1,"Lines":[],"Distance":3,"DestinationSectorId":9,"DestinationHex":"0101"}'),
                (7, '1910', 'Freight', '{"Effect":1,"Lines":[],"Distance":2,"DestinationSectorId":99,"DestinationHex":"0202"}'),
                (7, '1911', 'Passengers', '{}'),
                (99, '0303', 'Freight', '{}');
            """;

    /// <summary>A campaign file as it was before sectors were named by abbreviation, with rows
    /// inserted by SQL so that later schema changes do not break this.</summary>
    private static void CreateOldCampaign(string path, string rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
        {
            db.GetService<IMigrator>().Migrate(Baseline);
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = rows;
        command.ExecuteNonQuery();
    }

    private static long Scalar(string path, string sql)
    {
        using var connection = new SqliteConnection(
            $"Data Source={path};Mode=ReadOnly;Pooling=False"
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }
}
