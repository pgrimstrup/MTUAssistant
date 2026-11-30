using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MTU.Core.Data;

/// <summary>Opens a SQLite data file through EF, read-only for queries or read/write for commands,
/// and brings a file up to its context's latest schema.</summary>
public static class DataFile
{
    /// <summary>Connections aren't pooled, so a file is released as soon as its context is
    /// disposed and a campaign file can be renamed or deleted straight away. A read/write
    /// connection never creates a file: <see cref="Migrate"/> does that deliberately.</summary>
    public static string ConnectionString(string path, bool readOnly) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString();

    public static DbContextOptions<TContext> Options<TContext>(
        string path,
        bool readOnly,
        bool durable = true
    )
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>().UseSqlite(
            ConnectionString(path, readOnly)
        );
        if (readOnly)
            builder
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
                .AddInterceptors(ReadOnlyGuard.Instance);
        else if (!durable)
            builder.AddInterceptors(UnsyncedWrites.Instance);
        return builder.Options;
    }

    /// <summary>Creates the file if it is missing and applies any pending migrations. A file that
    /// is already up to date is only read.</summary>
    public static void Migrate<TContext>(
        string path,
        Func<DbContextOptions<TContext>, TContext> create,
        bool durable = true
    )
        where TContext : DbContext
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        if (File.Exists(path))
        {
            using var current = create(Options<TContext>(path, readOnly: true));
            if (!current.Database.GetPendingMigrations().Any())
                return;
        }
        else
        {
            // An empty file is an empty SQLite database. Creating it here, not through EF, keeps it
            // in rollback-journal mode: one self-contained file with no -wal or -shm beside it,
            // which a file kept in git or copied by the user needs.
            File.Create(path).Dispose();
        }
        using var db = create(Options<TContext>(path, readOnly: false, durable));
        db.Database.Migrate();
        // EF switches a database it creates itself to write-ahead logging. Make sure this one
        // stays on the rollback journal whatever EF did.
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
    }

    /// <summary>Stops a context that was opened for a query from saving. SQLite would reject the
    /// write anyway; this names the mistake.</summary>
    private sealed class ReadOnlyGuard : SaveChangesInterceptor
    {
        public static ReadOnlyGuard Instance { get; } = new();

        private static InvalidOperationException Error() =>
            new("This data file was opened read-only for a query. Open it with Write() to save.");

        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result
        ) => throw Error();

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => throw Error();
    }

    /// <summary>Skips the wait for writes to reach the disk; see <see cref="DataLocations.Durable"/>.</summary>
    private sealed class UnsyncedWrites : DbConnectionInterceptor
    {
        public static UnsyncedWrites Instance { get; } = new();

        private static void Apply(DbConnection connection)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA synchronous = OFF;";
            command.ExecuteNonQuery();
        }

        public override void ConnectionOpened(
            DbConnection connection,
            ConnectionEndEventData eventData
        ) => Apply(connection);

        public override Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default
        )
        {
            Apply(connection);
            return Task.CompletedTask;
        }
    }
}
