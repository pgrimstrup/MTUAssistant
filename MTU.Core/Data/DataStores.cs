using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;

namespace MTU.Core.Data;

/// <summary>One data file, opened afresh for each operation. Queries call <see cref="Read"/>, which
/// opens the file read-only, and commands call <see cref="Write"/>. Dispose the context when the
/// operation is done.</summary>
public abstract class DataStore<TContext>(
    Func<DbContextOptions<TContext>, TContext> create,
    bool durable
)
    where TContext : DbContext
{
    private readonly ConcurrentDictionary<
        (string Path, bool ReadOnly),
        DbContextOptions<TContext>
    > options = new();

    /// <summary>The file this store opens now.</summary>
    public abstract string Path { get; }

    /// <summary>A context for a query. The file is opened read-only and nothing is tracked, so the
    /// query cannot change the file.</summary>
    public TContext Read() => Open(Path, readOnly: true);

    /// <summary>A context for a command: adding, editing or deleting.</summary>
    public TContext Write() => Open(Path, readOnly: false);

    /// <summary>Creates the file if it is missing and applies pending migrations.</summary>
    public void EnsureReady() => DataFile.Migrate(Path, create, durable);

    protected TContext Open(string path, bool readOnly) =>
        create(
            options.GetOrAdd(
                (path, readOnly),
                key => DataFile.Options<TContext>(key.Path, key.ReadOnly, durable)
            )
        );
}

/// <summary>charted-space.dat in the repository's data directory.</summary>
public sealed class ChartedSpaceStore(DataLocations locations)
    : DataStore<ChartedSpaceDbContext>(o => new ChartedSpaceDbContext(o), locations.Durable)
{
    public override string Path => locations.ChartedSpacePath;
}

/// <summary>core-data.dat in the repository's data directory.</summary>
public sealed class CoreDataStore(DataLocations locations)
    : DataStore<CoreDataDbContext>(o => new CoreDataDbContext(o), locations.Durable)
{
    public override string Path => locations.CoreDataPath;
}

/// <summary>The data file of the current campaign. Switching campaigns changes which file the
/// next operation opens.</summary>
public sealed class CampaignStore(CampaignLibrary library, DataLocations locations)
    : DataStore<CampaignDbContext>(o => new CampaignDbContext(o), locations.Durable)
{
    /// <summary>Throws when no campaign is selected.</summary>
    public override string Path => library.CurrentPath;

    /// <summary>The current campaign's key: its file name without the extension.</summary>
    public string Key =>
        library.CurrentKey ?? throw new InvalidOperationException("No campaign is selected.");

    public bool HasCampaign => library.CurrentKey is not null;

    /// <summary>True when the key names a campaign file in the user's folder.</summary>
    public bool Exists(string? key) => library.Exists(key);

    /// <summary>A query on a named campaign's file, whether or not it is the current one.</summary>
    public CampaignDbContext Read(string key) => Open(library.PathFor(key), readOnly: true);

    /// <summary>A command on a named campaign's file, whether or not it is the current one.</summary>
    public CampaignDbContext Write(string key) => Open(library.PathFor(key), readOnly: false);
}
