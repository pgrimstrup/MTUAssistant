using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace MTU.Core.Data;

/// <summary>The base of the three data-file contexts. A context opens its file read-only, so a
/// query can never change the file (and a file kept in version control stays unchanged when it is
/// only looked at). It opens the file read-write only while it writes: during SaveChanges, inside
/// a <see cref="Write"/> scope (for ExecuteUpdate, ExecuteDelete and raw SQL), inside a
/// transaction from <see cref="BeginWriteTransactionAsync"/>, and while migrating. A write outside
/// those fails with SQLite's "attempt to write a readonly database".</summary>
public abstract class DataFileContext(DbContextOptions options) : DbContext(options)
{
    private static readonly ModeInterceptor Interceptor = new();
    private int writers;

    /// <summary>True while the context opens its file read-write.</summary>
    public bool IsWriting => writers > 0;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(Interceptor);

    /// <summary>Opens the file read-write until the returned scope is disposed. Scopes nest. It
    /// cannot start inside a read transaction, which already holds a read-only connection.</summary>
    public IDisposable Write()
    {
        if (writers == 0)
            Reopen();
        writers++;
        return new WriteScope(this);
    }

    /// <summary>Begins a transaction on a read-write connection. Disposing the transaction ends
    /// the write; later queries open the file read-only again.</summary>
    public async Task<IDbContextTransaction> BeginWriteTransactionAsync(
        CancellationToken cancellationToken = default
    )
    {
        var scope = Write();
        try
        {
            return new WriteTransaction(
                await Database.BeginTransactionAsync(cancellationToken),
                scope
            );
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        using (Write())
            return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        using (Write())
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Creates the file, or applies its pending migrations, and leaves an up-to-date
    /// file untouched: only a file that needs migrating is opened read-write. New files use the
    /// rollback journal rather than write-ahead logging, so a file is one self-contained file
    /// with no -wal or -shm beside it and can be opened read-only.</summary>
    public void MigrateIfNeeded()
    {
        var path = new SqliteConnectionStringBuilder(Database.GetConnectionString()).DataSource;
        if (File.Exists(path) && !UsesWriteAheadLog(path) && !Database.GetPendingMigrations().Any())
            return;
        using (Write())
        {
            Database.Migrate();
            Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
    }

    /// <summary>True when a SQLite file is in write-ahead-log mode, read from its header bytes
    /// without opening it: SQLite creates -wal and -shm files even for a read-only connection to
    /// such a file.</summary>
    public static bool UsesWriteAheadLog(string path)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            var header = new byte[20];
            return stream.Read(header, 0, header.Length) == header.Length
                && header[18] == 2
                && header[19] == 2;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private void EndWrite()
    {
        writers--;
        if (writers == 0)
            Reopen();
    }

    // The mode is applied when the connection next opens, so close it if it is open now.
    private void Reopen()
    {
        if (Database.CurrentTransaction is not null)
            throw new InvalidOperationException(
                "A data file cannot switch between reading and writing inside a transaction. "
                    + "Begin the transaction with BeginWriteTransactionAsync."
            );
        Database.CloseConnection();
    }

    private sealed class WriteScope(DataFileContext context) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            context.EndWrite();
        }
    }

    private sealed class WriteTransaction(IDbContextTransaction inner, IDisposable scope)
        : IDbContextTransaction
    {
        public Guid TransactionId => inner.TransactionId;

        public void Commit() => inner.Commit();

        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            inner.CommitAsync(cancellationToken);

        public void Rollback() => inner.Rollback();

        public Task RollbackAsync(CancellationToken cancellationToken = default) =>
            inner.RollbackAsync(cancellationToken);

        public void Dispose()
        {
            inner.Dispose();
            scope.Dispose();
        }

        public async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            scope.Dispose();
        }
    }

    /// <summary>Sets the SQLite open mode each time a context opens its connection.</summary>
    private sealed class ModeInterceptor : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result
        )
        {
            SetMode(connection, eventData);
            return result;
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            SetMode(connection, eventData);
            return ValueTask.FromResult(result);
        }

        private static void SetMode(DbConnection connection, ConnectionEventData eventData)
        {
            if (eventData.Context is not DataFileContext context)
                return;
            var builder = new SqliteConnectionStringBuilder(connection.ConnectionString)
            {
                Mode = context.IsWriting ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadOnly,
            };
            connection.ConnectionString = builder.ToString();
        }
    }
}
