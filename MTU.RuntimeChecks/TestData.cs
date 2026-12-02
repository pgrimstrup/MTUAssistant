using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

/// <summary>A throwaway data folder for the checks: charted-space.dat, core-data.dat and a file per
/// campaign, in a new temp directory that is deleted on disposal. The campaigns named are created in
/// order, so they get IDs 1, 2, 3 and so on.</summary>
public sealed class TestData : IAsyncDisposable
{
    private readonly ServiceProvider provider;
    private readonly AsyncServiceScope scope;
    private readonly List<IAsyncDisposable> opened = [];

    private TestData(string directory, ServiceProvider provider)
    {
        DataDirectory = directory;
        this.provider = provider;
        scope = provider.CreateAsyncScope();
    }

    public string DataDirectory { get; }
    public MtuDataPaths Paths => provider.GetRequiredService<MtuDataPaths>();
    public CampaignDatabases Files => provider.GetRequiredService<CampaignDatabases>();
    public IServiceProvider Services => scope.ServiceProvider;
    public CoreDataDbContext Core => Get<CoreDataDbContext>();
    public ChartedSpaceDbContext ChartedSpace => Get<ChartedSpaceDbContext>();

    /// <summary>A new service scope, as a later request would get.</summary>
    public AsyncServiceScope NewScope() => provider.CreateAsyncScope();

    public T Get<T>()
        where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>A new temp folder with migrated charted-space and core-data files and the named
    /// campaigns. The legacy mtu.dat path points into the folder and does not exist.</summary>
    public static async Task<TestData> CreateAsync(params string[] campaigns)
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "mtu-checks-" + Guid.NewGuid().ToString("N")
        );
        var paths = new MtuDataPaths(directory, Path.Combine(directory, "legacy", "mtu.dat"));
        var services = new ServiceCollection();
        services.AddMtuDatabase(paths);
        var data = new TestData(directory, services.BuildServiceProvider());
        await data.Core.Database.MigrateAsync();
        await data.ChartedSpace.Database.MigrateAsync();
        foreach (var name in campaigns)
            data.Files.Create(name);
        return data;
    }

    /// <summary>Opens a campaign's file. It is disposed with the test data, so callers need not.</summary>
    public CampaignDbContext Campaign(int campaignId)
    {
        var db = Files.Open(campaignId);
        opened.Add(db);
        return db;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var db in opened)
            await db.DisposeAsync();
        await scope.DisposeAsync();
        await provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(DataDirectory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
