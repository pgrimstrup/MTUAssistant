using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

/// <summary>The one-time move from the single legacy mtu.dat to the split data files. It runs at
/// startup when charted-space.dat does not exist and mtu.dat does. Everything is built in a staging
/// folder and moved into place at the end, charted-space.dat last, so a failed or interrupted
/// migration leaves no new files behind and runs again next time. mtu.dat is only read.</summary>
public static class LegacyDataMigration
{
    /// <summary>The last migration of the old single-file schema. mtu.dat must be at this version,
    /// which every copy of the app before the split applied at startup.</summary>
    public const string FinalLegacyMigration = "20261127113500_StarshipPrototype";

    private const string StagingFolderName = ".migration";

    /// <summary>True when a migration is due: there is a legacy file but no charted-space.dat. It is
    /// skipped when core-data.dat or a campaign file already exists, so deleting charted-space.dat
    /// to re-import the sectors never overwrites newer data with the old file.</summary>
    public static bool IsDue(MtuDataPaths paths) =>
        !File.Exists(paths.ChartedSpacePath)
        && File.Exists(paths.LegacyDatabasePath)
        && !File.Exists(paths.CoreDataPath)
        && !(
            Directory.Exists(paths.CampaignsDirectory)
            && Directory
                .EnumerateFiles(paths.CampaignsDirectory, "*" + MtuDataPaths.CampaignExtension)
                .Any()
        );

    /// <summary>Migrates the legacy data when it is due. Returns true when it ran. Throws, having
    /// removed every new file, when the migration fails.</summary>
    public static bool Run(MtuDataPaths paths)
    {
        var staging = Path.Combine(paths.DataDirectory, StagingFolderName);
        if (Directory.Exists(staging))
            DeleteStaging(staging);
        if (!IsDue(paths))
            return false;
        var moved = new List<string>();
        try
        {
            Directory.CreateDirectory(staging);
            var stagedCampaigns = Path.Combine(staging, MtuDataPaths.CampaignsFolderName);
            Directory.CreateDirectory(stagedCampaigns);
            var chartedSpace = Path.Combine(staging, MtuDataPaths.ChartedSpaceFileName);
            var coreData = Path.Combine(staging, MtuDataPaths.CoreDataFileName);
            var campaigns = new List<string>();

            using (var legacy = new SqliteConnection(ReadOnly(paths.LegacyDatabasePath)))
            {
                legacy.Open();
                RequireFinalSchema(legacy);
                var campaignRows = Query(
                    legacy,
                    "SELECT \"Id\", \"Name\" FROM \"Campaigns\" ORDER BY \"Id\"",
                    r => (Id: r.GetInt32(0), Name: r.GetString(1))
                );

                using (
                    var db = new ChartedSpaceDbContext(ChartedSpaceDbContext.Options(chartedSpace))
                )
                    db.Database.Migrate();
                Copy(
                    chartedSpace,
                    paths.LegacyDatabasePath,
                    connection =>
                    {
                        foreach (
                            var table in new[]
                            {
                                "Sectors",
                                "SectorNames",
                                "Subsectors",
                                "Allegiances",
                                "Systems",
                                "Borders",
                                "Routes",
                                "SectorRefreshState",
                            }
                        )
                            CopyTable(connection, table);
                    }
                );

                using (var db = new CoreDataDbContext(CoreDataDbContext.Options(coreData)))
                    db.Database.Migrate();
                Copy(coreData, paths.LegacyDatabasePath, CopyCoreData);

                // Duplicate campaign names in the old file each get their own file.
                var taken = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (var (id, name) in campaignRows)
                {
                    var fileName = CampaignDatabases.FileName(name, taken);
                    taken[fileName] = null;
                    var path = Path.Combine(stagedCampaigns, fileName);
                    using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
                        db.Database.Migrate();
                    Copy(path, paths.LegacyDatabasePath, c => CopyCampaign(c, id));
                    CampaignDatabases.ReserveIdRange(path, id);
                    campaigns.Add(path);
                }
            }

            SqliteConnection.ClearAllPools();
            Directory.CreateDirectory(paths.CampaignsDirectory);
            Move(coreData, paths.CoreDataPath, moved);
            foreach (var path in campaigns)
                Move(path, Path.Combine(paths.CampaignsDirectory, Path.GetFileName(path)), moved);
            // charted-space.dat marks the migration as done, so it goes last.
            Move(chartedSpace, paths.ChartedSpacePath, moved);
            DeleteStaging(staging);
            return true;
        }
        catch (Exception ex)
        {
            SqliteConnection.ClearAllPools();
            foreach (var path in moved)
                CampaignDatabases.DeleteFiles(path);
            DeleteStaging(staging);
            throw new InvalidOperationException(
                $"Unable to move the data in {paths.LegacyDatabasePath} into the new data files. "
                    + "The new files were removed and the old file was left unchanged. "
                    + ex.Message,
                ex
            );
        }
    }

    private static void CopyCoreData(SqliteConnection connection)
    {
        CopyTable(connection, "Equipment");
        // The old file's Cover Protection replaces the seeded defaults, edits and all.
        Execute(connection, "DELETE FROM main.\"CoverProtections\"");
        CopyTable(connection, "CoverProtections");
        Execute(
            connection,
            """
            INSERT INTO main."Animals" ("Id", "Name", "Description", "Speed", "TokenImage", "Hits",
                "AnimalType", "Behaviour", "Traits")
            SELECT c."Id", c."Name",
                CASE WHEN a."Description" <> '' THEN a."Description" ELSE c."Description" END,
                c."Speed", c."TokenImage", a."Hits", a."AnimalType", a."Behaviour", a."Traits"
            FROM legacy."Animals" a JOIN legacy."Characters" c ON c."Id" = a."CharacterId";

            INSERT INTO main."AnimalAttacks" ("Id", "AnimalId", "Name", "Damage")
            SELECT "Id", "CharacterId", "Name", "Damage" FROM legacy."AnimalAttacks"
            WHERE "CharacterId" IN (SELECT "Id" FROM main."Animals");

            INSERT INTO main."AnimalSkills" ("AnimalId", "Name", "Level")
            SELECT "CharacterId", "Name", "Level" FROM legacy."CharacterSkills"
            WHERE "CharacterId" IN (SELECT "Id" FROM main."Animals") ORDER BY "Id";

            INSERT INTO main."AnimalInjuryTolerances" ("AnimalId", "Sequence", "Tolerance")
            SELECT "CharacterId", "Sequence", "Tolerance" FROM legacy."CharacterInjuryTolerances"
            WHERE "CharacterId" IN (SELECT "Id" FROM main."Animals") ORDER BY "Id";
            """
        );
    }

    private static void CopyCampaign(SqliteConnection connection, int campaignId)
    {
        var campaign = $"\"CampaignId\" = {campaignId}";
        CopyTable(connection, "Campaigns", $"\"Id\" = {campaignId}");
        CopyTable(connection, "Characters", $"{campaign} AND \"IsAnimal\" = 0");
        const string ownCharacters = "\"CharacterId\" IN (SELECT \"Id\" FROM main.\"Characters\")";
        CopyTable(connection, "NPCs", ownCharacters);
        CopyTable(connection, "CharacterSkills", ownCharacters);
        CopyTable(connection, "CareerTerms", ownCharacters);
        CopyTable(connection, "CharacterInjuryTolerances", ownCharacters);
        CopyTable(connection, "CharacterEquipment", ownCharacters);
        CopyTable(connection, "Scenes", campaign);
        // Tokens of animals now point at the shared animal instead of a character.
        Execute(
            connection,
            $"""
            INSERT INTO main."SceneTokens" ("Id", "SceneId", "CharacterId", "AnimalId", "Name",
                "HasCustomName", "InstanceNumber", "IsVisible", "Column", "Row")
            SELECT t."Id", t."SceneId",
                CASE WHEN c."IsAnimal" = 1 THEN NULL ELSE t."CharacterId" END,
                CASE WHEN c."IsAnimal" = 1 THEN t."CharacterId" END,
                t."Name", t."HasCustomName", t."InstanceNumber", t."IsVisible", t."Column", t."Row"
            FROM legacy."SceneTokens" t JOIN legacy."Characters" c ON c."Id" = t."CharacterId"
            WHERE t."SceneId" IN (SELECT "Id" FROM main."Scenes")
                AND ((c."IsAnimal" = 0 AND c.{campaign})
                    OR (c."IsAnimal" = 1 AND EXISTS (
                        SELECT 1 FROM legacy."Animals" a WHERE a."CharacterId" = c."Id")));
            """
        );
        CopyTable(connection, "Starships", campaign);
        CopyTable(
            connection,
            "StarshipSystems",
            "\"StarshipId\" IN (SELECT \"Id\" FROM main.\"Starships\")"
        );
        // Saved markets used to be shared, so each campaign starts with a copy of them all.
        CopyTable(connection, "TradeMarkets");
        CopyTable(connection, "TransportMarkets");
    }

    private static void RequireFinalSchema(SqliteConnection legacy)
    {
        string? latest;
        try
        {
            latest = Query(
                    legacy,
                    "SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\" DESC LIMIT 1",
                    r => r.GetString(0)
                )
                .SingleOrDefault();
        }
        catch (SqliteException ex)
        {
            throw new InvalidOperationException("mtu.dat is not an MTU Assistant data file.", ex);
        }
        if (latest != FinalLegacyMigration)
            throw new InvalidOperationException(
                $"mtu.dat is at schema version {latest ?? "(none)"}, but {FinalLegacyMigration} is "
                    + "needed. Open it once with the previous version of MTU Assistant to update it."
            );
    }

    /// <summary>Opens the new file with the legacy one attached as "legacy", runs the copy in one
    /// transaction and checks the foreign keys.</summary>
    private static void Copy(string target, string legacyPath, Action<SqliteConnection> copy)
    {
        using var connection = new SqliteConnection(MtuDataPaths.ConnectionString(target));
        connection.Open();
        Execute(connection, "PRAGMA foreign_keys = ON");
        using (var attach = connection.CreateCommand())
        {
            attach.CommandText = "ATTACH DATABASE $path AS legacy";
            attach.Parameters.AddWithValue("$path", legacyPath);
            attach.ExecuteNonQuery();
        }
        using (var transaction = connection.BeginTransaction())
        {
            copy(connection);
            transaction.Commit();
        }
        var problems = Query(connection, "PRAGMA main.foreign_key_check", r => r.GetString(0));
        if (problems.Count > 0)
            throw new InvalidOperationException(
                $"Copied rows in {string.Join(", ", problems.Distinct())} refer to missing rows."
            );
        Execute(connection, "DETACH DATABASE legacy");
    }

    /// <summary>Copies the rows of a table whose columns in the new file all exist, with the same
    /// names, in the legacy file.</summary>
    private static void CopyTable(SqliteConnection connection, string table, string? where = null)
    {
        var columns = Query(
            connection,
            $"SELECT name FROM pragma_table_info('{table}', 'main')",
            r => $"\"{r.GetString(0)}\""
        );
        var list = string.Join(", ", columns);
        Execute(
            connection,
            $"INSERT INTO main.\"{table}\" ({list}) SELECT {list} FROM legacy.\"{table}\""
                + (where is null ? "" : $" WHERE {where}")
        );
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<T> Query<T>(
        SqliteConnection connection,
        string sql,
        Func<SqliteDataReader, T> read
    )
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
            rows.Add(read(reader));
        return rows;
    }

    private static string ReadOnly(string path) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
        }.ToString();

    private static void Move(string from, string to, List<string> moved)
    {
        File.Move(from, to);
        moved.Add(to);
    }

    private static void DeleteStaging(string staging)
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(staging, recursive: true);
    }
}
