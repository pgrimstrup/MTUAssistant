using Microsoft.AspNetCore.HttpOverrides;
using MTU.Core;
using MTU.Core.Data;
using MTU.Mapping;
using MTU.TravellerMap;
using MTUAssistant.Components;
using MTUAssistant.Services;

namespace MTUAssistant
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();

            builder.Services.AddTravellerMapClient();
            var paths = MtuDataPaths.Default;
            builder.Services.AddMtuDatabase(paths);
            builder.AddMtuAuthentication(paths);
            builder.Services.AddTransient<TravellerMapRefreshWorker>();
            builder.Services.AddScoped<TravellerMapRefreshService>();
            builder.Services.AddScoped<MapPointerLocation>();
            builder.Services.AddScoped<SelectedWorldState>();
            builder.Services.AddScoped<TradingSelectionState>();
            builder.Services.AddScoped<BattlemapState>();

            var app = builder.Build();

            app.Services.MigrateMtuDatabase();
            await app.PrepareMtuAuthenticationAsync();
            await app.Services.GetRequiredService<SystemDataProvider>().InitializeAsync();
            // Prepare map projections before requests are accepted.
            _ = app.Services.GetRequiredService<MapDataService>();

            // Configure the HTTP request pipeline.
            // Behind a reverse proxy (nginx, IIS, a load balancer) on the same machine, take the
            // client address and https scheme from the proxy, so redirects, secure cookies and the
            // rate limits see the real request.
            app.UseForwardedHeaders(
                new ForwardedHeadersOptions
                {
                    ForwardedHeaders =
                        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                }
            );
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseHttpsRedirection();

            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseAntiforgery();

            // Scripts, styles and images are public so the sign-in and landing pages can use them.
            // Everything else, including the map API, scene images, data file downloads and the
            // Blazor hub, falls under the Admin fallback policy.
            app.MapStaticAssets().AllowAnonymous();
            app.MapMtuMap();
            app.MapSceneImages();
            app.MapDataFiles();
            app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
            app.MapAdditionalIdentityEndpoints();

            await app.RunAsync();
        }
    }
}
