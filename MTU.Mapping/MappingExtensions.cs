using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MTU.Core;

namespace MTU.Mapping;

public static class MappingExtensions
{
    public static IEndpointRouteBuilder MapMtuMap(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/api/map/overview",
            async (MapDataService service, CancellationToken ct) =>
                Results.Ok(await service.GetOverviewAsync(ct))
        );
        endpoints.MapGet(
            "/api/map/sectors/{sector}",
            async (string sector, MapDataService service, CancellationToken ct) =>
                await service.GetSectorAsync(sector, ct) is { } worlds
                    ? Results.Ok(worlds)
                    : Results.NotFound()
        );
        return endpoints;
    }
}
