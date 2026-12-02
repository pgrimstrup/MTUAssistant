using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using MTU.Core.Data;
using MTUAssistant.Components.Account.Pages;
using MTUAssistant.Components.Account.Pages.Manage;

namespace Microsoft.AspNetCore.Routing;

internal static class IdentityComponentsEndpointRouteBuilderExtensions
{
    // These endpoints are required by the Identity Razor components defined in the /Components/Account/Pages directory of this project.
    public static IEndpointConventionBuilder MapAdditionalIdentityEndpoints(
        this IEndpointRouteBuilder endpoints
    )
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var accountGroup = endpoints.MapGroup("/Account");

        // Anyone can start an external sign-in or sign out; the fallback policy would otherwise
        // limit them to Admins.
        accountGroup
            .MapPost(
                "/PerformExternalLogin",
                (
                    HttpContext context,
                    [FromServices] SignInManager<MtuUser> signInManager,
                    [FromForm] string provider,
                    [FromForm] string returnUrl
                ) =>
                {
                    IEnumerable<KeyValuePair<string, StringValues>> query =
                    [
                        new("ReturnUrl", returnUrl),
                        new("Action", ExternalLogin.LoginCallbackAction),
                    ];

                    var redirectUrl = UriHelper.BuildRelative(
                        context.Request.PathBase,
                        "/Account/ExternalLogin",
                        QueryString.Create(query)
                    );

                    var properties = signInManager.ConfigureExternalAuthenticationProperties(
                        provider,
                        redirectUrl
                    );
                    return TypedResults.Challenge(properties, [provider]);
                }
            )
            .AllowAnonymous();

        accountGroup
            .MapPost(
                "/Logout",
                async (
                    [FromServices] SignInManager<MtuUser> signInManager,
                    [FromForm] string? returnUrl
                ) =>
                {
                    await signInManager.SignOutAsync();
                    return TypedResults.LocalRedirect($"~/{returnUrl}");
                }
            )
            .AllowAnonymous();

        var manageGroup = accountGroup.MapGroup("/Manage").RequireAuthorization();

        manageGroup.MapPost(
            "/LinkExternalLogin",
            async (
                HttpContext context,
                [FromServices] SignInManager<MtuUser> signInManager,
                [FromForm] string provider
            ) =>
            {
                // Clear the existing external cookie to ensure a clean login process
                await context.SignOutAsync(IdentityConstants.ExternalScheme);

                var redirectUrl = UriHelper.BuildRelative(
                    context.Request.PathBase,
                    "/Account/Manage/ExternalLogins",
                    QueryString.Create("Action", ExternalLogins.LinkLoginCallbackAction)
                );

                var properties = signInManager.ConfigureExternalAuthenticationProperties(
                    provider,
                    redirectUrl,
                    signInManager.UserManager.GetUserId(context.User)
                );
                return TypedResults.Challenge(properties, [provider]);
            }
        );

        // Signs this account out of every browser and device: a new security stamp fails the
        // stamp check on every other cookie and Blazor circuit within a minute.
        manageGroup
            .MapPost(
                "/SignOutEverywhere",
                async (
                    HttpContext context,
                    [FromServices] UserManager<MtuUser> userManager,
                    [FromServices] SignInManager<MtuUser> signInManager
                ) =>
                {
                    var user = await userManager.GetUserAsync(context.User);
                    if (user is not null)
                        await userManager.UpdateSecurityStampAsync(user);
                    await signInManager.SignOutAsync();
                    return TypedResults.LocalRedirect("~/Account/Login");
                }
            )
            .WithMetadata(new RequireAntiforgeryTokenAttribute());

        var loggerFactory = endpoints.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var downloadLogger = loggerFactory.CreateLogger("DownloadPersonalData");

        manageGroup
            .MapPost(
                "/DownloadPersonalData",
                async (HttpContext context, [FromServices] UserManager<MtuUser> userManager) =>
                {
                    var user = await userManager.GetUserAsync(context.User);
                    if (user is null)
                    {
                        return Results.NotFound(
                            $"Unable to load user with ID '{userManager.GetUserId(context.User)}'."
                        );
                    }

                    var userId = await userManager.GetUserIdAsync(user);
                    downloadLogger.LogInformation(
                        "User with ID '{UserId}' asked for their personal data.",
                        userId
                    );

                    // Only include personal data for download
                    var personalData = new Dictionary<string, string>();
                    var personalDataProps = typeof(MtuUser)
                        .GetProperties()
                        .Where(prop => Attribute.IsDefined(prop, typeof(PersonalDataAttribute)));
                    foreach (var p in personalDataProps)
                    {
                        personalData.Add(p.Name, p.GetValue(user)?.ToString() ?? "null");
                    }

                    var logins = await userManager.GetLoginsAsync(user);
                    foreach (var l in logins)
                    {
                        personalData.Add(
                            $"{l.LoginProvider} external login provider key",
                            l.ProviderKey
                        );
                    }

                    foreach (var role in await userManager.GetRolesAsync(user))
                        personalData.Add($"Role: {role}", role);

                    personalData.Add(
                        "Authenticator Key",
                        await userManager.GetAuthenticatorKeyAsync(user) ?? "null"
                    );
                    var fileBytes = JsonSerializer.SerializeToUtf8Bytes(personalData);

                    context.Response.Headers.TryAdd(
                        "Content-Disposition",
                        "attachment; filename=PersonalData.json"
                    );
                    return TypedResults.File(
                        fileBytes,
                        contentType: "application/json",
                        fileDownloadName: "PersonalData.json"
                    );
                }
            )
            .WithMetadata(new RequireAntiforgeryTokenAttribute());

        return accountGroup;
    }
}
