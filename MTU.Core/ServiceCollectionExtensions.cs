using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core.Data;

namespace MTU.Core;

public static class ServiceCollectionExtensions
{
    public const string DefaultCampaignName = "Default Campaign";

    /// <summary>Registers the data files: the scoped charted-space and core-data contexts, the
    /// <see cref="CampaignDatabases"/> that opens each campaign's own file, and the services.</summary>
    public static IServiceCollection AddMtuDatabase(
        this IServiceCollection services,
        MtuDataPaths? paths = null
    )
    {
        paths ??= MtuDataPaths.Default;
        Directory.CreateDirectory(paths.DataDirectory);

        services.AddSingleton(paths);
        services.AddDbContext<ChartedSpaceDbContext>(o =>
            o.UseSqlite(MtuDataPaths.ConnectionString(paths.ChartedSpacePath))
        );
        services.AddDbContext<CoreDataDbContext>(o =>
            o.UseSqlite(MtuDataPaths.ConnectionString(paths.CoreDataPath))
        );
        services.AddSingleton<CampaignDatabases>();
        services.AddSingleton<DataFileTransfer>();
        services.AddScoped<SectorImporter>();
        services.AddScoped<SectorDataService>();
        services.AddScoped<TradingService>();
        services.AddScoped<CampaignService>();
        services.AddScoped<SceneService>();
        services.AddScoped<CharacterService>();
        services.AddScoped<AugmentService>();
        services.AddScoped<CareerService>();
        services.AddScoped<NpcService>();
        services.AddScoped<AnimalService>();
        services.AddScoped<EquipmentService>();
        services.AddScoped<CoverProtectionService>();
        services.AddScoped<StarshipService>();
        services.AddScoped<PassengerMarketService>();
        services.AddScoped<FreightMarketService>();
        services.AddMtuCatalogue();
        return services;
    }

    /// <summary>Registers the shared read-only catalogue and its consumers; initialize it after migration.</summary>
    public static IServiceCollection AddMtuCatalogue(this IServiceCollection services)
    {
        services.AddSingleton<SystemDataProvider>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<WorldSelectionService>();
        services.AddSingleton<MapDataService>();
        return services;
    }

    /// <summary>Prepares the data files at startup: creates or migrates charted-space.dat and
    /// core-data.dat, migrates every campaign file, and creates a Default Campaign when there are
    /// none.</summary>
    public static void MigrateMtuDatabase(this IServiceProvider services)
    {
        using (var scope = services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ChartedSpaceDbContext>().MigrateIfNeeded();
            scope.ServiceProvider.GetRequiredService<CoreDataDbContext>().MigrateIfNeeded();
        }
        var campaigns = services.GetRequiredService<CampaignDatabases>();
        if (campaigns.List().Count == 0)
            campaigns.Create(DefaultCampaignName);
    }
}
