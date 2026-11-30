using Microsoft.Extensions.DependencyInjection;
using MTU.Core.Data;

namespace MTU.Core;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the three data stores and the services that use them. The stores open a
    /// data file afresh for each operation: read-only for a query, read/write for a command.</summary>
    public static IServiceCollection AddMtuDatabase(
        this IServiceCollection services,
        DataLocations locations
    )
    {
        services.AddSingleton(locations);
        services.AddSingleton<ChartedSpaceStore>();
        services.AddSingleton<CoreDataStore>();
        services.AddSingleton<CampaignLibrary>();
        services.AddSingleton<CampaignStore>();
        // The campaign in use is shared by every tab, so its change event has to be too.
        services.AddSingleton<CampaignService>();
        services.AddScoped<SectorImporter>();
        services.AddScoped<SectorDataService>();
        services.AddScoped<TradingService>();
        services.AddScoped<SceneService>();
        services.AddScoped<CharacterService>();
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

    /// <summary>Registers the shared read-only catalogue and its consumers; initialize it after
    /// <see cref="PrepareMtuData"/>.</summary>
    public static IServiceCollection AddMtuCatalogue(this IServiceCollection services)
    {
        services.AddSingleton<SystemDataProvider>();
        services.AddSingleton<ISearchService, SearchService>();
        services.AddSingleton<WorldSelectionService>();
        services.AddSingleton<MapDataService>();
        return services;
    }

    /// <summary>Makes the data files ready at startup: creates a shared file that is missing,
    /// applies pending migrations, and selects the campaign to use, creating the Default Campaign
    /// when the user has none.</summary>
    public static void PrepareMtuData(this IServiceProvider services)
    {
        services.GetRequiredService<ChartedSpaceStore>().EnsureReady();
        services.GetRequiredService<CoreDataStore>().EnsureReady();
        services.GetRequiredService<CampaignLibrary>().EnsureCurrent();
    }
}
