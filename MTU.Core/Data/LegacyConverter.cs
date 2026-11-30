using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace MTU.Core.Data;

/// <summary>One line of a conversion report: how many rows the old file held and how many the new
/// files hold between them.</summary>
public sealed record LegacyTableCount(string Table, long Legacy, long Converted, string Note = "")
{
    public bool Matches => Legacy == Converted;
}

public sealed record LegacyConversionReport(
    IReadOnlyList<string> Files,
    IReadOnlyList<LegacyTableCount> Counts,
    string? CurrentCampaign
)
{
    public bool Matches => Counts.All(c => c.Matches);
}

/// <summary>Splits the old single-file database, mtu.dat, into charted-space.dat, core-data.dat and
/// one file per campaign. It is run once, from MTU.DataTools. The old file is only ever copied:
/// the conversion reads the copy, so mtu.dat is left exactly as it was.</summary>
public static class LegacyConverter
{
    public const string LegacyFileName = "mtu.dat";

    /// <summary>The last migration of the single-file schema. The old file must be on it.</summary>
    public const string RequiredMigration = "20261127113500_StarshipPrototype";

    private static readonly string[] ChartedSpaceTables =
    [
        "Sectors",
        "SectorNames",
        "Subsectors",
        "Allegiances",
        "Systems",
        "Borders",
        "Routes",
        "SectorRefreshState",
    ];

    // Tables holding rows of a campaign's characters, in an order that satisfies foreign keys.
    private static readonly string[] CharacterTables =
    [
        "NPCs",
        "CharacterSkills",
        "CareerTerms",
        "CharacterInjuryTolerances",
        "CharacterEquipment",
    ];

    private const string AnimalIds = "(SELECT \"CharacterId\" FROM legacy.\"Animals\")";

    public static LegacyConversionReport Convert(string legacyPath, DataLocations locations)
    {
        if (!File.Exists(legacyPath))
            throw new FileNotFoundException($"There is no file at {legacyPath}.", legacyPath);
        var work = Directory.CreateTempSubdirectory("mtu-convert-").FullName;
        try
        {
            var copy = Path.Combine(work, LegacyFileName);
            File.Copy(legacyPath, copy);
            // A write-ahead log holds changes that are not in the main file yet.
            if (File.Exists(legacyPath + "-wal"))
                File.Copy(legacyPath + "-wal", copy + "-wal");
            RequireCurrentSchema(copy);
            var campaigns = ReadCampaigns(copy);
            RequireEmptyTargets(locations, campaigns);

            var files = new List<string>();
            ConvertChartedSpace(copy, locations);
            files.Add(locations.ChartedSpacePath);
            ConvertCoreData(copy, locations);
            files.Add(locations.CoreDataPath);
            foreach (var campaign in campaigns)
            {
                ConvertCampaign(copy, locations, campaign);
                files.Add(locations.CampaignPath(campaign.Key));
            }
            var current = (
                campaigns.FirstOrDefault(c => c.IsActive) ?? campaigns.FirstOrDefault()
            )?.Key;
            if (current is not null)
                File.WriteAllText(
                    locations.SettingsPath,
                    JsonSerializer.Serialize(
                        new { currentCampaign = current },
                        new JsonSerializerOptions { WriteIndented = true }
                    )
                );
            return new(files, Count(copy, locations, campaigns), current);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(work, recursive: true);
        }
    }

    private sealed record LegacyCampaign(int Id, string Name, bool IsActive, string Key);

    private static SqliteConnection Open(string path, bool readOnly = false)
    {
        var connection = new SqliteConnection(DataFile.ConnectionString(path, readOnly));
        connection.Open();
        return connection;
    }

    /// <summary>Opens a new data file with the copy of the old one attached as "legacy".</summary>
    private static SqliteConnection OpenWithLegacy(string path, string legacyCopy)
    {
        var connection = Open(path);
        using var attach = connection.CreateCommand();
        attach.CommandText = "ATTACH DATABASE $path AS legacy";
        attach.Parameters.AddWithValue("$path", legacyCopy);
        attach.ExecuteNonQuery();
        return connection;
    }

    private static long Execute(
        SqliteConnection connection,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        return command.ExecuteNonQuery();
    }

    private static long Scalar(
        SqliteConnection connection,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        return System.Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static List<string> Columns(SqliteConnection connection, string schema, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM pragma_table_info($table, $schema)";
        command.Parameters.AddWithValue("$table", table);
        command.Parameters.AddWithValue("$schema", schema);
        using var reader = command.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read())
            columns.Add(reader.GetString(0));
        return columns;
    }

    /// <summary>Copies a table's rows from the old file, keeping their Ids. Only the columns both
    /// files have are copied, which is how the columns the split removes are left behind.</summary>
    private static void Copy(
        SqliteConnection connection,
        string table,
        string? where = null,
        params (string Name, object Value)[] parameters
    )
    {
        var legacy = Columns(connection, "legacy", table);
        var shared = Columns(connection, "main", table)
            .Where(c => legacy.Contains(c, StringComparer.OrdinalIgnoreCase))
            .Select(c => $"\"{c}\"")
            .ToArray();
        if (shared.Length == 0)
            throw new InvalidOperationException($"The old file has no {table} table to copy.");
        var list = string.Join(", ", shared);
        Execute(
            connection,
            $"INSERT INTO main.\"{table}\" ({list}) SELECT {list} FROM legacy.\"{table}\""
                + (where is null ? "" : $" WHERE {where}"),
            parameters
        );
    }

    private static void RequireCurrentSchema(string copy)
    {
        using var legacy = Open(copy);
        using var command = legacy.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory'";
        string? latest = null;
        if (System.Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
        {
            command.CommandText =
                "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\" DESC LIMIT 1";
            latest = command.ExecuteScalar() as string;
        }
        if (latest != RequiredMigration)
            throw new InvalidOperationException(
                $"The old file is on schema '{latest ?? "none"}', not '{RequiredMigration}'. Run the last single-file version of the app once to bring it up to date, then convert again."
            );
    }

    private static List<LegacyCampaign> ReadCampaigns(string copy)
    {
        using var legacy = Open(copy);
        using var command = legacy.CreateCommand();
        command.CommandText =
            "SELECT \"Id\", \"Name\", \"IsActive\" FROM \"Campaigns\" ORDER BY \"Id\"";
        using var reader = command.ExecuteReader();
        var campaigns = new List<LegacyCampaign>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var name = reader.GetString(1);
            var slug = CampaignLibrary.Slug(name);
            var key = slug;
            // Two campaigns can share a name, or differ only in punctuation.
            for (var number = 2; !keys.Add(key); number++)
                key = $"{slug}-{number}";
            campaigns.Add(new(reader.GetInt32(0), name, reader.GetBoolean(2), key));
        }
        return campaigns;
    }

    /// <summary>Refuses to convert over existing data: a campaign file that is already there, or a
    /// shared file that already holds sectors, animals or equipment.</summary>
    private static void RequireEmptyTargets(
        DataLocations locations,
        IReadOnlyList<LegacyCampaign> campaigns
    )
    {
        foreach (var campaign in campaigns)
            if (File.Exists(locations.CampaignPath(campaign.Key)))
                throw new InvalidOperationException(
                    $"{locations.CampaignPath(campaign.Key)} already exists. Move it away before converting."
                );
        static bool HasRows(string path, params string[] tables)
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                return false;
            using var connection = Open(path, readOnly: true);
            foreach (var table in tables)
                if (
                    Scalar(
                        connection,
                        "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name",
                        ("$name", table)
                    ) > 0
                    && Scalar(connection, $"SELECT COUNT(*) FROM \"{table}\"") > 0
                )
                    return true;
            return false;
        }
        if (HasRows(locations.ChartedSpacePath, "Sectors"))
            throw new InvalidOperationException(
                $"{locations.ChartedSpacePath} already holds sector data. Move it away before converting."
            );
        if (HasRows(locations.CoreDataPath, "Animals", "Equipment"))
            throw new InvalidOperationException(
                $"{locations.CoreDataPath} already holds animals or equipment. Move it away before converting."
            );
    }

    private static void ConvertChartedSpace(string copy, DataLocations locations)
    {
        new ChartedSpaceStore(locations).EnsureReady();
        using (var connection = OpenWithLegacy(locations.ChartedSpacePath, copy))
        {
            using var transaction = connection.BeginTransaction();
            foreach (var table in ChartedSpaceTables)
                Copy(connection, table);
            transaction.Commit();
        }
        Compact(locations.ChartedSpacePath);
    }

    private static void ConvertCoreData(string copy, DataLocations locations)
    {
        new CoreDataStore(locations).EnsureReady();
        using (var connection = OpenWithLegacy(locations.CoreDataPath, copy))
        {
            using var transaction = connection.BeginTransaction();
            // The cover table as the old file has it, edits included, replaces the seeded one.
            Execute(connection, "DELETE FROM main.\"CoverProtections\"");
            Copy(connection, "CoverProtections");
            Copy(connection, "Equipment");
            // An animal was a Characters row with an Animals profile. It becomes one Animals row
            // that keeps the character's Id, so the scene tokens that point at it still do.
            Execute(
                connection,
                """
                INSERT INTO main."Animals"
                    ("Id", "Name", "Speed", "TokenImage", "Hits", "AnimalType", "Behaviour", "Traits", "Description")
                SELECT a."CharacterId", c."Name", c."Speed", c."TokenImage", a."Hits", a."AnimalType",
                    a."Behaviour", a."Traits", a."Description"
                FROM legacy."Animals" a
                JOIN legacy."Characters" c ON c."Id" = a."CharacterId"
                """
            );
            Execute(
                connection,
                """
                INSERT INTO main."AnimalAttacks" ("Id", "AnimalId", "Name", "Damage")
                SELECT "Id", "CharacterId", "Name", "Damage" FROM legacy."AnimalAttacks"
                """
            );
            Execute(
                connection,
                $"""
                INSERT INTO main."AnimalSkills" ("AnimalId", "Name", "Level")
                SELECT "CharacterId", "Name", "Level" FROM legacy."CharacterSkills"
                WHERE "CharacterId" IN {AnimalIds}
                ORDER BY "Id"
                """
            );
            Execute(
                connection,
                $"""
                INSERT INTO main."AnimalInjuryTolerances" ("AnimalId", "Sequence", "Tolerance")
                SELECT "CharacterId", "Sequence", "Tolerance" FROM legacy."CharacterInjuryTolerances"
                WHERE "CharacterId" IN {AnimalIds}
                ORDER BY "Id"
                """
            );
            transaction.Commit();
        }
        Compact(locations.CoreDataPath);
    }

    private static void ConvertCampaign(
        string copy,
        DataLocations locations,
        LegacyCampaign campaign
    )
    {
        var path = locations.CampaignPath(campaign.Key);
        DataFile.Migrate<CampaignDbContext>(path, o => new CampaignDbContext(o), locations.Durable);
        using var connection = OpenWithLegacy(path, copy);
        using var transaction = connection.BeginTransaction();
        var id = ("$campaign", (object)campaign.Id);
        // The campaign's own characters. Animals have moved to core-data.dat.
        const string characters =
            "(SELECT \"Id\" FROM legacy.\"Characters\" WHERE \"CampaignId\" = $campaign AND \"IsAnimal\" = 0)";
        Copy(connection, "Campaigns", "\"Id\" = $campaign", id);
        Copy(connection, "Characters", "\"CampaignId\" = $campaign AND \"IsAnimal\" = 0", id);
        foreach (var table in CharacterTables)
            Copy(connection, table, $"\"CharacterId\" IN {characters}", id);
        Copy(connection, "Scenes", "\"CampaignId\" = $campaign", id);
        // A token of an animal now names the animal; any other token keeps its character.
        Execute(
            connection,
            $"""
            INSERT INTO main."SceneTokens"
                ("Id", "SceneId", "CharacterId", "AnimalId", "Name", "HasCustomName", "InstanceNumber",
                 "IsVisible", "Column", "Row")
            SELECT t."Id", t."SceneId",
                CASE WHEN c."IsAnimal" = 1 THEN NULL ELSE t."CharacterId" END,
                CASE WHEN c."IsAnimal" = 1 THEN t."CharacterId" END,
                t."Name", t."HasCustomName", t."InstanceNumber", t."IsVisible", t."Column", t."Row"
            FROM legacy."SceneTokens" t
            JOIN legacy."Scenes" s ON s."Id" = t."SceneId"
            JOIN legacy."Characters" c ON c."Id" = t."CharacterId"
            WHERE s."CampaignId" = $campaign AND (c."IsAnimal" = 1 OR c."CampaignId" = $campaign)
            """,
            id
        );
        Copy(connection, "Starships", "\"CampaignId\" = $campaign", id);
        Copy(
            connection,
            "StarshipSystems",
            "\"StarshipId\" IN (SELECT \"Id\" FROM legacy.\"Starships\" WHERE \"CampaignId\" = $campaign)",
            id
        );
        // Markets were shared by every campaign, so each campaign starts with all of them.
        Copy(connection, "TradeMarkets");
        Copy(connection, "TransportMarkets");
        transaction.Commit();
    }

    /// <summary>Rewrites a file at its smallest size, as one file with no journal beside it.</summary>
    private static void Compact(string path)
    {
        using var connection = Open(path);
        Execute(connection, "VACUUM");
    }

    private static List<LegacyTableCount> Count(
        string copy,
        DataLocations locations,
        IReadOnlyList<LegacyCampaign> campaigns
    )
    {
        // Opened read/write like every other use of the copy: it is only a copy, and a
        // write-ahead-log database can't be read cleanly through a read-only connection.
        using var legacy = Open(copy);
        long Old(string table, string? where = null) =>
            Scalar(
                legacy,
                $"SELECT COUNT(*) FROM \"{table}\"" + (where is null ? "" : $" WHERE {where}")
            );
        static long New(string path, string table)
        {
            using var connection = Open(path, readOnly: true);
            return Scalar(connection, $"SELECT COUNT(*) FROM \"{table}\"");
        }
        long InCampaigns(string table) =>
            campaigns.Sum(c => New(locations.CampaignPath(c.Key), table));
        const string animal = "\"CharacterId\" IN (SELECT \"CharacterId\" FROM \"Animals\")";
        const string notAnimal = "\"CharacterId\" NOT IN (SELECT \"CharacterId\" FROM \"Animals\")";
        var counts = new List<LegacyTableCount>();
        foreach (var table in ChartedSpaceTables)
            counts.Add(new(table, Old(table), New(locations.ChartedSpacePath, table)));
        foreach (var table in new[] { "Equipment", "CoverProtections", "Animals", "AnimalAttacks" })
            counts.Add(new(table, Old(table), New(locations.CoreDataPath, table)));
        counts.Add(
            new(
                "AnimalSkills",
                Old("CharacterSkills", animal),
                New(locations.CoreDataPath, "AnimalSkills"),
                "from CharacterSkills"
            )
        );
        counts.Add(
            new(
                "AnimalInjuryTolerances",
                Old("CharacterInjuryTolerances", animal),
                New(locations.CoreDataPath, "AnimalInjuryTolerances"),
                "from CharacterInjuryTolerances"
            )
        );
        counts.Add(new("Campaigns", Old("Campaigns"), InCampaigns("Campaigns"), "one per file"));
        counts.Add(
            new("Characters", Old("Characters", "\"IsAnimal\" = 0"), InCampaigns("Characters"))
        );
        counts.Add(new("NPCs", Old("NPCs"), InCampaigns("NPCs")));
        foreach (
            var table in new[]
            {
                "CharacterSkills",
                "CareerTerms",
                "CharacterInjuryTolerances",
                "CharacterEquipment",
            }
        )
            counts.Add(new(table, Old(table, notAnimal), InCampaigns(table)));
        counts.Add(new("Scenes", Old("Scenes"), InCampaigns("Scenes")));
        counts.Add(new("SceneTokens", Old("SceneTokens"), InCampaigns("SceneTokens")));
        counts.Add(new("Starships", Old("Starships"), InCampaigns("Starships")));
        counts.Add(new("StarshipSystems", Old("StarshipSystems"), InCampaigns("StarshipSystems")));
        foreach (var table in new[] { "TradeMarkets", "TransportMarkets" })
            counts.Add(
                new(
                    table,
                    Old(table) * campaigns.Count,
                    InCampaigns(table),
                    $"copied into each of {campaigns.Count} campaign file(s)"
                )
            );
        return counts;
    }
}
