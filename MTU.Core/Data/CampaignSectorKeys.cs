using Microsoft.Data.Sqlite;

namespace MTU.Core.Data;

/// <summary>Helps the CampaignSectorAbbreviations migration, which turns the charted-space sector
/// IDs a campaign file used to store into sector abbreviations. The abbreviations are in
/// charted-space.dat, which a migration of a campaign file cannot read, so before an older campaign
/// file is migrated this copies the sector ID to abbreviation map into it as the SectorKeyMap
/// table. The migration converts with it and drops it.</summary>
internal static class CampaignSectorKeys
{
    public const string MapTable = "SectorKeyMap";

    /// <summary>Writes the map into a campaign file that still stores sector IDs. Does nothing for
    /// a new file or one already converted. Throws when the file names worlds but charted-space.dat
    /// has no sectors to name them with, so that the references are not thrown away.</summary>
    public static void Prepare(string campaignPath, string chartedSpacePath)
    {
        if (!File.Exists(campaignPath) || !StoresSectorIds(campaignPath))
            return;
        var map = ReadMap(chartedSpacePath);
        using var connection = new SqliteConnection(
            ConnectionString(campaignPath, readOnly: false)
        );
        connection.Open();
        if (map.Count == 0 && HasSectorReferences(connection))
            throw new InvalidOperationException(
                "This campaign file is from an older version, and its world references can only "
                    + $"be kept when the sector data is loaded. Load {MtuDataPaths.ChartedSpaceFileName} "
                    + "first, then try again."
            );
        using var transaction = connection.BeginTransaction();
        Execute(
            connection,
            transaction,
            $"""
            CREATE TABLE IF NOT EXISTS "{MapTable}" (
                "Id" INTEGER NOT NULL PRIMARY KEY, "Abbreviation" TEXT NOT NULL);
            DELETE FROM "{MapTable}";
            """
        );
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText =
                $"INSERT INTO \"{MapTable}\" (\"Id\", \"Abbreviation\") VALUES ($id, $abbreviation)";
            var id = insert.Parameters.Add("$id", SqliteType.Integer);
            var abbreviation = insert.Parameters.Add("$abbreviation", SqliteType.Text);
            foreach (var (sectorId, text) in map)
            {
                id.Value = sectorId;
                abbreviation.Value = text;
                insert.ExecuteNonQuery();
            }
        }
        transaction.Commit();
    }

    private static bool StoresSectorIds(string campaignPath)
    {
        using var connection = new SqliteConnection(ConnectionString(campaignPath, readOnly: true));
        connection.Open();
        return Scalar(
                connection,
                "SELECT COUNT(*) FROM pragma_table_info('Campaigns') WHERE \"name\" = 'LocationSectorId'"
            ) > 0;
    }

    private static bool HasSectorReferences(SqliteConnection connection) =>
        Scalar(
            connection,
            """
            SELECT (SELECT COUNT(*) FROM "Campaigns" WHERE "LocationSectorId" IS NOT NULL)
                + (SELECT COUNT(*) FROM "TradeMarkets") + (SELECT COUNT(*) FROM "TransportMarkets")
            """
        ) > 0;

    /// <summary>Sector ID to abbreviation for the milieu the app shows. Empty when there is no
    /// charted-space file or it has no sectors.</summary>
    private static Dictionary<long, string> ReadMap(string chartedSpacePath)
    {
        var map = new Dictionary<long, string>();
        if (!File.Exists(chartedSpacePath))
            return map;
        try
        {
            using var connection = new SqliteConnection(
                ConnectionString(chartedSpacePath, readOnly: true)
            );
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT "Id", "Abbreviation" FROM "Sectors"
                WHERE "Milieu" = $milieu AND "Abbreviation" IS NOT NULL AND "Abbreviation" <> ''
                """;
            command.Parameters.AddWithValue("$milieu", TravellerMapRefreshWorker.Milieu);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                map[reader.GetInt64(0)] = reader.GetString(1);
        }
        catch (SqliteException)
        {
            // Not a charted-space file with sector IDs: there is nothing to map from.
            map.Clear();
        }
        return map;
    }

    private static string ConnectionString(string path, bool readOnly) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString();

    private static long Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static void Execute(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql
    )
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
