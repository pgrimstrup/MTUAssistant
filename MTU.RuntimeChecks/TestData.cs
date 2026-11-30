using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

/// <summary>A throwaway set of data files for one check: charted-space.dat and core-data.dat in a
/// data folder, and campaign files in a user folder, all under a temporary directory that is
/// deleted on Dispose. The files are real, so the read-only/read-write split is what the app has.</summary>
public sealed class TestData : IDisposable
{
    public const string DefaultCampaign = "Test Campaign";

    private readonly ServiceProvider provider;
    private readonly IServiceScope scope;

    /// <summary>Creates the two shared files and, unless campaign is null, one campaign that is
    /// made current.</summary>
    public TestData(string? campaign = DefaultCampaign)
    {
        Root = Path.Combine(Path.GetTempPath(), "mtu-checks", Guid.NewGuid().ToString("N"));
        Locations = new DataLocations(Path.Combine(Root, "data"), Path.Combine(Root, "user"))
        {
            Durable = false,
        };
        var services = new ServiceCollection();
        services.AddMtuDatabase(Locations);
        provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        Space.EnsureReady();
        Core.EnsureReady();
        Directory.CreateDirectory(Locations.UserDirectory);
        if (campaign is not null)
            AddCampaign(campaign);
        scope = provider.CreateScope();
    }

    public string Root { get; }
    public DataLocations Locations { get; }

    /// <summary>The root provider, for the singletons (stores, catalogue, CampaignService).</summary>
    public IServiceProvider Provider => provider;

    public ChartedSpaceStore Space => provider.GetRequiredService<ChartedSpaceStore>();
    public CoreDataStore Core => provider.GetRequiredService<CoreDataStore>();
    public CampaignLibrary Library => provider.GetRequiredService<CampaignLibrary>();
    public CampaignStore Campaign => provider.GetRequiredService<CampaignStore>();
    public CampaignService Campaigns => provider.GetRequiredService<CampaignService>();
    public CharacterService Characters => Get<CharacterService>();
    public NpcService Npcs => Get<NpcService>();
    public AnimalService Animals => Get<AnimalService>();
    public EquipmentService Equipment => Get<EquipmentService>();
    public CoverProtectionService Cover => Get<CoverProtectionService>();
    public CareerService Careers => Get<CareerService>();
    public SceneService Scenes => Get<SceneService>();
    public StarshipService Starships => Get<StarshipService>();
    public TradingService Trading => Get<TradingService>();
    public PassengerMarketService Passengers => Get<PassengerMarketService>();
    public FreightMarketService Freight => Get<FreightMarketService>();
    public SectorDataService SectorData => Get<SectorDataService>();
    public SectorImporter Importer => Get<SectorImporter>();

    public T Get<T>()
        where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>Creates a campaign file, makes it the current campaign and returns its key.</summary>
    public string AddCampaign(string name)
    {
        var key = Library.Create(name, 1, 1105, null, null).Key;
        Library.Select(key);
        return key;
    }

    /// <summary>Makes another campaign the current one.</summary>
    public void Use(string key) => Library.Select(key);

    /// <summary>Runs an action with another campaign current, then switches back.</summary>
    public async Task InCampaignAsync(string key, Func<Task> action)
    {
        var previous = Library.CurrentKey;
        Library.Select(key);
        try
        {
            await action();
        }
        finally
        {
            if (previous is not null)
                Library.Select(previous);
        }
    }

    /// <summary>The SHA-256 of every file under the data and user folders, by path.</summary>
    public Dictionary<string, string> FileHashes() =>
        Directory
            .EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToDictionary(
                p => Path.GetRelativePath(Root, p),
                p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))
            );

    public void Dispose()
    {
        scope.Dispose();
        provider.Dispose();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder left behind is not worth failing a check for.
        }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>Counts the queries EF sends, from any context, while it is alive. The stores open their
/// own contexts, so this listens to EF's diagnostics rather than attaching an interceptor.</summary>
public sealed class SqlReadCounter
    : IObserver<DiagnosticListener>,
        IObserver<KeyValuePair<string, object?>>,
        IDisposable
{
    private readonly IDisposable all;
    private readonly List<IDisposable> subscriptions = [];
    public int Reads;

    public SqlReadCounter() => all = DiagnosticListener.AllListeners.Subscribe(this);

    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == DbLoggerCategory.Name)
            lock (subscriptions)
                subscriptions.Add(listener.Subscribe(this));
    }

    public void OnNext(KeyValuePair<string, object?> diagnostic)
    {
        if (
            diagnostic.Key == RelationalEventId.CommandExecuting.Name
            && diagnostic.Value is CommandEventData { ExecuteMethod: DbCommandMethod.ExecuteReader }
        )
            Interlocked.Increment(ref Reads);
    }

    public void OnCompleted() { }

    public void OnError(Exception error) { }

    public void Dispose()
    {
        all.Dispose();
        lock (subscriptions)
            foreach (var subscription in subscriptions)
                subscription.Dispose();
    }
}
