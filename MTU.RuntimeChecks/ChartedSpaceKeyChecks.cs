using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MTU.Core.Data;
using MTU.Core.Models;

/// <summary>Sectors, subsectors and systems are keyed by sector abbreviation, letter and hex rather
/// than by row ID. These checks cover the migration that re-keys an existing charted-space.dat, and
/// the sector import that writes the keys.</summary>
public static class ChartedSpaceKeyChecks
{
    private const string Baseline = "20261202010000_ChartedSpaceBaseline";

    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    public static async Task RunAsync()
    {
        await MigratedAsync();
        await ImportedAsync();
        Console.WriteLine(
            "Charted-space sectors, subsectors and systems re-keyed by abbreviation, letter and hex, old sector IDs kept for older campaign files, schema matching the model, rollback, and imports by abbreviation passed."
        );
    }

    private static async Task MigratedAsync()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "mtu-checks-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "charted-space.dat");
        try
        {
            CreateOldFile(path);
            await using (var db = new ChartedSpaceDbContext(ChartedSpaceDbContext.Options(path)))
            {
                db.MigrateIfNeeded();
                var sectors = await db
                    .Sectors.AsNoTracking()
                    .OrderBy(s => s.Abbreviation)
                    .ToListAsync();
                Check(
                    sectors.Select(s => s.Abbreviation).SequenceEqual(["Core", "Dene", "Spin"]),
                    "Sectors are keyed by abbreviation; one without an abbreviation, or with another sector's, is dropped"
                );
                Check(
                    sectors[0] is { Milieu: "M1105", Name: "Core", X: 0, Y: 0 }
                        && sectors[2]
                            is {
                                Milieu: "M1105",
                                Name: "Spinward Marches",
                                X: -4,
                                Y: -1,
                                Tags: "Official",
                                Credits: "Credits",
                                Source: "Source",
                                Stylesheet: "style"
                            }
                        && sectors[2].DataImportedUtc == new DateTime(2026, 11, 2, 11, 30, 0),
                    "A sector keeps its data, and of two with one abbreviation the M1105 one is kept"
                );
                Check(
                    (await db.LegacySectorIds.AsNoTracking().OrderBy(k => k.Id).ToListAsync())
                        .Select(k => (k.Id, k.Abbreviation))
                        .SequenceEqual([(7, "Spin"), (9, "Dene"), (20, "Core")]),
                    "The old sector IDs are kept for the sectors that remain"
                );
                var systems = await db.Systems.AsNoTracking().OrderBy(s => s.Hex).ToListAsync();
                Check(
                    systems
                        .Select(s => (s.SectorAbbreviation, s.Hex, s.Name))
                        .SequenceEqual([("Spin", "1910", "Regina"), ("Spin", "1911", "Other")])
                        && systems[0]
                            is {
                                SubsectorLetter: "C",
                                RelX: -110,
                                RelY: -70,
                                Uwp: "A788899-C",
                                Remarks: "Ri",
                                Ix: "{ 4 }",
                                Ex: "(D7E+5)",
                                Cx: "[9C6D]",
                                N: "BcCeF",
                                B: "NS",
                                Z: "A",
                                Pbg: "703",
                                W: "8",
                                A: "ImDd",
                                Stellar: "F7 V"
                            },
                    "Systems are keyed by sector abbreviation and hex and keep their data; those of dropped sectors go"
                );
                Check(
                    await db.Subsectors.AsNoTracking().SingleAsync()
                        is { SectorAbbreviation: "Spin", Letter: "C", Name: "Regina" },
                    "Subsectors are keyed by sector abbreviation and letter"
                );
                Check(
                    await db.SectorNames.AsNoTracking().SingleAsync()
                        is {
                            Id: 31,
                            SectorAbbreviation: "Spin",
                            Text: "Spinward Marches",
                            Lang: "en",
                            Source: "src"
                        }
                        && await db.Allegiances.AsNoTracking().SingleAsync()
                            is {
                                Id: 41,
                                SectorAbbreviation: "Spin",
                                Code: "ImDd",
                                Name: "Third Imperium, Domain of Deneb",
                                Base: "Im",
                                ShortName: "Deneb"
                            }
                        && await db.Borders.AsNoTracking().SingleAsync()
                            is {
                                Id: 51,
                                SectorAbbreviation: "Spin",
                                Path: "0101 0102",
                                Allegiance: "ImDd",
                                Color: "red",
                                Style: "solid",
                                RawJson: "{}"
                            }
                        && await db.Routes.AsNoTracking().SingleAsync()
                            is {
                                Id: 61,
                                SectorAbbreviation: "Spin",
                                Start: "1910",
                                End: "0208",
                                StartOffsetX: 0,
                                StartOffsetY: 0,
                                EndOffsetX: 1,
                                EndOffsetY: 0,
                                Allegiance: "ImDd",
                                Type: "Xboat",
                                Color: "green",
                                Style: "dashed",
                                Width: 1.5,
                                RawJson: "{}"
                            },
                    "Names, allegiances, borders and routes keep their rows and refer to their sector by abbreviation"
                );
                Check(
                    (await db.SectorRefreshState.AsNoTracking().SingleAsync()).LastRefreshUtc
                        == new DateTime(2026, 11, 2, 12, 0, 0),
                    "The last refresh time is untouched"
                );
            }
            SqliteConnection.ClearAllPools();
            Check(
                !DataFileContext.UsesWriteAheadLog(path)
                    && Rows(path, "PRAGMA foreign_key_check").Count == 0
                    && Rows(path, "PRAGMA integrity_check").SequenceEqual(["ok"]),
                "The re-keyed file is sound and is left without write-ahead logging"
            );

            // The tables are rebuilt by hand-written SQL, so compare them with what the model makes.
            var modelPath = Path.Combine(directory, "model.dat");
            await using (
                var model = new ChartedSpaceDbContext(ChartedSpaceDbContext.Options(modelPath))
            )
            using (model.Write())
                await model.Database.EnsureCreatedAsync();
            SqliteConnection.ClearAllPools();
            var migrated = Schema(path);
            var expected = Schema(modelPath);
            Check(
                migrated.SequenceEqual(expected),
                "The migrated schema differs from the model: "
                    + string.Join(
                        "; ",
                        migrated
                            .Except(expected)
                            .Select(l => "+" + l)
                            .Concat(expected.Except(migrated).Select(l => "-" + l))
                    )
            );

            // Going back restores the sector IDs, so an older build reads the same sectors.
            await using (var db = new ChartedSpaceDbContext(ChartedSpaceDbContext.Options(path)))
            using (db.Write())
                db.GetService<IMigrator>().Migrate(Baseline);
            SqliteConnection.ClearAllPools();
            Check(
                Rows(path, """SELECT "Id" || ':' || "Abbreviation" FROM "Sectors" ORDER BY "Id" """)
                    .SequenceEqual(["7:Spin", "9:Dene", "20:Core"])
                    && Rows(
                            path,
                            """SELECT "SectorId" || ':' || "Hex" FROM "Systems" ORDER BY "Hex" """
                        )
                        .SequenceEqual(["7:1910", "7:1911"])
                    && Rows(
                            path,
                            """
                            SELECT "SectorId" FROM "Subsectors" UNION ALL
                            SELECT "SectorId" FROM "SectorNames" UNION ALL
                            SELECT "SectorId" FROM "Allegiances" UNION ALL
                            SELECT "SectorId" FROM "Borders" UNION ALL
                            SELECT "SectorId" FROM "Routes"
                            """
                        )
                        .SequenceEqual(["7", "7", "7", "7", "7"])
                    && Rows(
                            path,
                            "SELECT COUNT(*) FROM sqlite_master WHERE name = 'LegacySectorIds'"
                        )
                        .SequenceEqual(["0"])
                    && Rows(path, "PRAGMA foreign_key_check").Count == 0,
                "Rolling back restores the sector IDs and the rows that refer to them"
            );
            await using (var db = new ChartedSpaceDbContext(ChartedSpaceDbContext.Options(path)))
            {
                db.MigrateIfNeeded();
                Check(
                    await db.Systems.CountAsync(s => s.SectorAbbreviation == "Spin") == 2
                        && await db.LegacySectorIds.CountAsync() == 3,
                    "A rolled-back file is re-keyed again"
                );
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task ImportedAsync()
    {
        await using var data = await TestData.CreateAsync();
        var db = data.ChartedSpace;
        db.LegacySectorIds.Add(new LegacySectorIdEntity { Id = 7, Abbreviation = "Spin" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var importer = new SectorImporter(db);
        SectorSummary Summary(int x, string? abbreviation) =>
            new()
            {
                X = x,
                Y = -1,
                Milieu = "M1105",
                Abbreviation = abbreviation,
                Names = [new SectorName { Text = "Sector " + x }],
            };
        SectorData Data(string name, string? abbreviation = null) =>
            new()
            {
                Abbreviation = abbreviation,
                Systems =
                [
                    new StarSystem { Hex = "1910", Name = name },
                    new StarSystem { Hex = "1910", Name = "Repeated hex" },
                    new StarSystem { Hex = "0101", Name = "Corner" },
                ],
            };
        var metadata = new SectorMetadata
        {
            Subsectors =
            [
                new MetadataSubsector { Index = "C", Name = "Regina" },
                new MetadataSubsector { Index = "C", Name = "Repeated letter" },
            ],
        };

        await importer.ImportAsync(Summary(-4, " Spin "), Data("First"), metadata);
        await importer.ImportAsync(Summary(-4, "Spin"), Data("Second"), metadata);
        Check(
            (await db.Sectors.AsNoTracking().SingleAsync()).Abbreviation == "Spin"
                && (await db.Systems.AsNoTracking().OrderBy(s => s.Hex).ToListAsync())
                    .Select(s => (s.SectorAbbreviation, s.Hex, s.Name, s.SubsectorLetter))
                    .SequenceEqual([
                        ("Spin", "0101", "Corner", "A"),
                        ("Spin", "1910", "Second", "C"),
                    ])
                && await db.Subsectors.AsNoTracking().SingleAsync()
                    is { SectorAbbreviation: "Spin", Letter: "C", Name: "Regina" },
            "A refresh replaces a sector's systems and subsectors under the same keys, one row per hex and letter"
        );

        // The data file's abbreviation is used when the sector list has none.
        await importer.ImportAsync(Summary(-3, null), Data("Deneb world", "Dene"), metadata);
        Check(
            await db.Systems.CountAsync(s => s.SectorAbbreviation == "Dene") == 2
                && await db.Sectors.CountAsync() == 2,
            "A sector takes its abbreviation from its data when the sector list gives none"
        );

        // A sector with a new abbreviation takes the place of the one that was at its position.
        await importer.ImportAsync(Summary(-4, "Spnw"), Data("Renamed"), metadata);
        Check(
            (await db.Sectors.AsNoTracking().OrderBy(s => s.Abbreviation).ToListAsync())
                .Select(s => (s.Abbreviation, s.X))
                .SequenceEqual([("Dene", -3), ("Spnw", -4)])
                && !await db.Systems.AnyAsync(s => s.SectorAbbreviation == "Spin")
                && !await db.Subsectors.AnyAsync(s => s.SectorAbbreviation == "Spin")
                && !await db.SectorNames.AnyAsync(s => s.SectorAbbreviation == "Spin")
                && await db.Systems.CountAsync(s => s.SectorAbbreviation == "Spnw") == 2,
            "A sector whose abbreviation changed replaces the one at its position, with its contents"
        );

        // A sector that moved keeps its key and takes its new position.
        await importer.ImportAsync(Summary(-2, "Dene"), Data("Moved"), metadata);
        Check(
            await db.Sectors.AsNoTracking().SingleAsync(s => s.Abbreviation == "Dene") is { X: -2 }
                && await db.Sectors.CountAsync() == 2,
            "A sector imported at a new position keeps its key"
        );

        try
        {
            await importer.ImportAsync(Summary(-1, " "), Data("Nameless"), metadata);
            throw new Exception("A sector without an abbreviation was stored");
        }
        catch (InvalidDataException) { }
        db.ChangeTracker.Clear();
        Check(
            await db.Sectors.CountAsync() == 2 && await db.Systems.CountAsync() == 4,
            "A sector without an abbreviation is refused and nothing is changed"
        );
        Check(
            await db.LegacySectorIds.AsNoTracking().SingleAsync()
                is { Id: 7, Abbreviation: "Spin" },
            "Imports leave the old sector IDs alone"
        );
    }

    /// <summary>A charted-space file as it was when its rows had IDs, with rows inserted by SQL so
    /// that later schema changes do not break this. Sector 7 (Spin) has contents; 9 is Dene; 11 has
    /// Spin's abbreviation in another milieu; 12 and 13 have no abbreviation; 3 and 20 share Core,
    /// the lower ID in another milieu.</summary>
    private static void CreateOldFile(string path)
    {
        using (var db = new ChartedSpaceDbContext(ChartedSpaceDbContext.Options(path)))
        using (db.Write())
        {
            db.GetService<IMigrator>().Migrate(Baseline);
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Sectors (Id, X, Y, Milieu, Name, Abbreviation, Tags, Credits, Source,
                    DataImportedUtc, Stylesheet) VALUES
                (3, 0, 0, 'M1900', 'Core later', 'Core', NULL, NULL, NULL, NULL, NULL),
                (7, -4, -1, 'M1105', 'Spinward Marches', 'Spin', 'Official', 'Credits', 'Source',
                    '2026-11-02 11:30:00', 'style'),
                (9, -3, -1, 'M1105', 'Deneb', 'Dene', NULL, NULL, NULL, NULL, NULL),
                (11, -4, -1, 'M1900', 'Spinward Marches later', 'spin', NULL, NULL, NULL, NULL, NULL),
                (12, -2, -1, 'M1105', 'Unnamed', NULL, NULL, NULL, NULL, NULL, NULL),
                (13, -1, -1, 'M1105', 'Blank', '', NULL, NULL, NULL, NULL, NULL),
                (20, 0, 0, 'M1105', 'Core', 'Core', NULL, NULL, NULL, NULL, NULL);
            INSERT INTO SectorNames (Id, SectorId, Text, Lang, Source) VALUES
                (31, 7, 'Spinward Marches', 'en', 'src'), (32, 12, 'Unnamed', NULL, NULL);
            INSERT INTO Subsectors (Id, SectorId, Letter, Name) VALUES
                (1, 7, 'C', 'Regina'), (2, 11, 'C', 'Later Regina'), (3, 13, 'A', 'Blank');
            INSERT INTO Allegiances (Id, SectorId, Code, Name, Base, ShortName) VALUES
                (41, 7, 'ImDd', 'Third Imperium, Domain of Deneb', 'Im', 'Deneb'),
                (42, 11, 'ImDd', 'Later', NULL, NULL);
            INSERT INTO Systems (Id, SectorId, SubsectorLetter, Hex, RelX, RelY, Name, Uwp, Remarks,
                    Ix, Ex, Cx, N, B, Z, Pbg, W, A, Stellar) VALUES
                (101, 7, 'C', '1910', -110, -70, 'Regina', 'A788899-C', 'Ri', '{ 4 }', '(D7E+5)',
                    '[9C6D]', 'BcCeF', 'NS', 'A', '703', '8', 'ImDd', 'F7 V'),
                (102, 7, 'C', '1911', -110, -69, 'Other', '', '', '', '', '', '', '', '', '', '', '', ''),
                (103, 11, 'C', '1910', -110, -70, 'Later Regina', '', '', '', '', '', '', '', '', '',
                    '', '', ''),
                (104, 12, 'A', '0101', -64, -79, 'Lost', '', '', '', '', '', '', '', '', '', '', '', ''),
                (105, 3, 'A', '0101', 0, -39, 'Later Core', '', '', '', '', '', '', '', '', '', '', '',
                    '');
            INSERT INTO Borders (Id, SectorId, Path, Allegiance, Color, Style, RawJson) VALUES
                (51, 7, '0101 0102', 'ImDd', 'red', 'solid', '{}'),
                (52, 11, '0101 0102', NULL, NULL, NULL, '{}');
            INSERT INTO Routes (Id, SectorId, Start, End, StartOffsetX, StartOffsetY, EndOffsetX,
                    EndOffsetY, Allegiance, Type, Color, Style, Width, RawJson) VALUES
                (61, 7, '1910', '0208', 0, 0, 1, 0, 'ImDd', 'Xboat', 'green', 'dashed', 1.5, '{}'),
                (62, 12, '0101', '0102', 0, 0, 0, 0, NULL, NULL, NULL, NULL, NULL, '{}');
            INSERT INTO SectorRefreshState (Id, LastRefreshUtc) VALUES (1, '2026-11-02 12:00:00');
            """;
        command.ExecuteNonQuery();
    }

    /// <summary>The tables, columns, keys, foreign keys and indexes of a file, one line each and
    /// sorted, leaving out how the creating SQL was laid out.</summary>
    private static List<string> Schema(string path)
    {
        var lines = new List<string>();
        var tables = Rows(
            path,
            """
            SELECT name FROM sqlite_master WHERE type = 'table'
                AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '\_\_EF%' ESCAPE '\'
            """
        );
        foreach (var table in tables)
        {
            lines.AddRange(
                Rows(
                    path,
                    $"""
                    SELECT 'column {table}.' || name || ' ' || type || ' notnull=' || "notnull"
                        || ' pk=' || pk || ' default=' || COALESCE(dflt_value, '')
                    FROM pragma_table_info('{table}')
                    """
                )
            );
            lines.AddRange(
                Rows(
                    path,
                    $"""
                    SELECT 'fk {table}.' || "from" || ' -> ' || "table" || '.' || "to" || ' '
                        || on_delete
                    FROM pragma_foreign_key_list('{table}')
                    """
                )
            );
            lines.AddRange(
                Rows(
                    path,
                    $"""
                    SELECT 'index ' || i.name || ' on {table} unique=' || i."unique" || ' ('
                        || (SELECT group_concat(name, ',') FROM pragma_index_info(i.name)) || ')'
                    FROM pragma_index_list('{table}') i WHERE i.origin = 'c'
                    """
                )
            );
            lines.Add(
                $"autoincrement {table}="
                    + Rows(
                        path,
                        $"SELECT sql LIKE '%AUTOINCREMENT%' FROM sqlite_master WHERE name = '{table}'"
                    )[0]
            );
        }
        lines.Sort(StringComparer.Ordinal);
        return lines;
    }

    private static List<string> Rows(string path, string sql)
    {
        using var connection = new SqliteConnection(
            $"Data Source={path};Mode=ReadOnly;Pooling=False"
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(Convert.ToString(reader.GetValue(0)) ?? "");
        return rows;
    }
}
