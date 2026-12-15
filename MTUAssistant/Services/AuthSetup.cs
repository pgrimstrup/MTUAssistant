using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MTU.Core.Auth;
using MTU.Core.Data;
using MTU.Core.Email;
using MTUAssistant.Components.Account;

namespace MTUAssistant.Services;

/// <summary>The "Authentication" configuration section.</summary>
public sealed class MtuAuthOptions
{
    public const string SectionName = "Authentication";

    /// <summary>Emails that become Admin when they sign in with Google and Google has verified
    /// them. Taking an email out of the list removes its Admin role at the next start.</summary>
    public string[] AdminEmails { get; set; } = [];
}

/// <summary>Sign-in and access control: ASP.NET Core Identity on user-auth.dat, the external
/// providers that are configured, the Admin-only fallback policy, lockout, rate limits, cookie
/// settings, Data Protection keys on disk and the account email sender.</summary>
public static class AuthSetup
{
    public const string RateLimitedMessage =
        "Too many attempts from this address. Wait a few minutes and try again.";

    public static WebApplicationBuilder AddMtuAuthentication(
        this WebApplicationBuilder builder,
        MtuDataPaths paths
    )
    {
        var services = builder.Services;
        var config = builder.Configuration;
        var development = builder.Environment.IsDevelopment();

        services.Configure<MtuAuthOptions>(config.GetSection(MtuAuthOptions.SectionName));

        // Keys on disk survive restarts and redeploys, so sign-ins and emailed links keep working.
        // On Windows they are encrypted at rest with DPAPI for the machine.
        var keys = services
            .AddDataProtection()
            .SetApplicationName("MTUAssistant")
            .PersistKeysToFileSystem(
                new DirectoryInfo(config["DataProtection:KeysDirectory"] ?? paths.KeysDirectory)
            );
        if (OperatingSystem.IsWindows())
            keys.ProtectKeysWithDpapi(protectToLocalMachine: true);

        services.AddDbContext<UserAuthDbContext>(o =>
            o.UseSqlite(MtuDataPaths.ConnectionString(paths.UserAuthPath))
        );

        services.AddCascadingAuthenticationState();
        services.AddScoped<IdentityRedirectManager>();
        services.AddScoped<
            AuthenticationStateProvider,
            IdentityRevalidatingAuthenticationStateProvider
        >();

        var authentication = services.AddAuthentication(options =>
        {
            options.DefaultScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
        });
        authentication.AddIdentityCookies();
        AddExternalProviders(authentication, config);

        services
            .AddIdentityCore<MtuUser>(IdentitySettings.Apply)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<UserAuthDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        // Confirmation, reset and email-change links expire after 2 hours. Reset and email-change
        // links work once, because using one changes the security stamp they are bound to.
        services.Configure<DataProtectionTokenProviderOptions>(o =>
            o.TokenLifespan = TimeSpan.FromHours(2)
        );
        // Every request checks the security stamp at least once a minute, so a password change,
        // "sign out everywhere" or a removed Admin role ends other sessions quickly.
        services.Configure<SecurityStampValidatorOptions>(o =>
            o.ValidationInterval = TimeSpan.FromMinutes(1)
        );

        services.ConfigureApplicationCookie(o =>
        {
            o.LoginPath = "/Account/Login";
            o.LogoutPath = "/Account/Logout";
            o.AccessDeniedPath = "/welcome";
            o.Cookie.Name = "MTU.Auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            // HTTPS only, except over plain http in Development (the "http" launch profile).
            o.Cookie.SecurePolicy = development
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            // Sign-ins are persistent (IdentitySettings.StaySignedIn), so this is also how long the
            // browser keeps the cookie. Sliding: a request in the second half of the time renews it.
            o.ExpireTimeSpan = IdentitySettings.SessionLifetime;
            o.SlidingExpiration = true;
            // API calls get a status code rather than a redirect to an HTML page.
            o.Events.OnRedirectToLogin = context => ApiOrRedirect(context, 401);
            o.Events.OnRedirectToAccessDenied = context => ApiOrRedirect(context, 403);
        });
        services.ConfigureExternalCookie(o =>
        {
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = development
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
        });

        // Everything needs Admin unless it says otherwise: a new page or endpoint is locked by
        // default. The landing, privacy, terms and sign-in pages opt out with [AllowAnonymous],
        // and the account pages need only a signed-in user.
        var admin = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireRole(AdminAccess.RoleName)
            .Build();
        services
            .AddAuthorizationBuilder()
            .AddPolicy(AdminAccess.PolicyName, admin)
            .SetFallbackPolicy(admin);

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (context, token) =>
            {
                context.HttpContext.Response.ContentType = "text/plain";
                await context.HttpContext.Response.WriteAsync(RateLimitedMessage, token);
            };
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var bucket = AccountRateLimits.For(context.Request.Method, context.Request.Path);
                var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return bucket switch
                {
                    AccountRateLimits.Bucket.SignIn => RateLimitPartition.GetFixedWindowLimiter(
                        $"sign-in:{client}",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = AccountRateLimits.SignInPermits,
                            Window = AccountRateLimits.SignInWindow,
                        }
                    ),
                    AccountRateLimits.Bucket.Email => RateLimitPartition.GetFixedWindowLimiter(
                        $"email:{client}",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = AccountRateLimits.EmailPermits,
                            Window = AccountRateLimits.EmailWindow,
                        }
                    ),
                    _ => RateLimitPartition.GetNoLimiter("none"),
                };
            });
        });

        var email = config.GetSection(EmailSettings.SectionName).Get<EmailSettings>() ?? new();
        services.AddSingleton(email);
        services.AddSingleton(sp =>
            EmailTransports.Create(
                email,
                sp.GetRequiredService<ILoggerFactory>(),
                development ? Console.Out : null
            )
        );
        services.AddSingleton<IEmailSender<MtuUser>, IdentityEmailSender>();

        return builder;
    }

    /// <summary>Adds Google, Microsoft and Apple when their keys are configured (user secrets in
    /// development, environment variables on the server). A provider without keys is left out, and
    /// its button doesn't appear.</summary>
    private static void AddExternalProviders(
        AuthenticationBuilder authentication,
        IConfiguration config
    )
    {
        var google = config.GetSection("Authentication:Google");
        if (HasKeys(google, "ClientId", "ClientSecret"))
            authentication.AddGoogle(o =>
            {
                o.ClientId = google["ClientId"]!;
                o.ClientSecret = google["ClientSecret"]!;
                // Admin and account merging depend on Google saying the email is verified.
                o.ClaimActions.MapJsonKey(ExternalEmail.VerifiedClaimType, "email_verified");
                o.ClaimActions.MapJsonKey(ExternalEmail.VerifiedClaimType, "verified_email");
            });

        var microsoft = config.GetSection("Authentication:Microsoft");
        if (HasKeys(microsoft, "ClientId", "ClientSecret"))
            authentication.AddMicrosoftAccount(o =>
            {
                o.ClientId = microsoft["ClientId"]!;
                o.ClientSecret = microsoft["ClientSecret"]!;
            });

        var apple = config.GetSection("Authentication:Apple");
        if (HasKeys(apple, "ClientId", "TeamId", "KeyId", "PrivateKey"))
            authentication.AddApple(o =>
            {
                o.ClientId = apple["ClientId"]!;
                o.TeamId = apple["TeamId"]!;
                o.KeyId = apple["KeyId"]!;
                // The .p8 key's PEM text, newlines included (or as \n in an environment variable).
                var key = apple["PrivateKey"]!.Replace("\\n", "\n");
                o.GenerateClientSecret = true;
                o.PrivateKey = (_, _) => Task.FromResult(key.AsMemory());
            });
    }

    private static bool HasKeys(IConfigurationSection section, params string[] keys) =>
        keys.All(k => !string.IsNullOrWhiteSpace(section[k]));

    private static Task ApiOrRedirect(
        Microsoft.AspNetCore.Authentication.RedirectContext<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> context,
        int status
    )
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = status;
            // Without this, UseStatusCodePagesWithReExecute would turn the empty 401/403 into the
            // Not Found page.
            if (
                context.HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodePagesFeature>() is
                { } pages
            )
                pages.Enabled = false;
            return Task.CompletedTask;
        }
        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    }

    /// <summary>Creates or migrates user-auth.dat, creates the Admin role and removes it from any
    /// account no longer in the admin list. Warns when no email provider or no Google sign-in is
    /// set up, since without Google nobody can become an Admin.</summary>
    public static async Task PrepareMtuAuthenticationAsync(this WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("MTU.Auth");
        await using var scope = app.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserAuthDbContext>().MigrateIfNeeded();
        var options = scope
            .ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MtuAuthOptions>>()
            .Value;
        var revoked = await AdminAccess.SeedAsync(
            scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
            scope.ServiceProvider.GetRequiredService<UserManager<MtuUser>>(),
            options.AdminEmails
        );
        foreach (var email in revoked)
            logger.LogWarning(
                "Removed the Admin role from {Email}: it is not in Authentication:AdminEmails.",
                email
            );
        if (options.AdminEmails.Length == 0)
            logger.LogWarning(
                "Authentication:AdminEmails is empty, so nobody can become an Admin."
            );

        var schemes = await scope
            .ServiceProvider.GetRequiredService<IAuthenticationSchemeProvider>()
            .GetAllSchemesAsync();
        if (!schemes.Any(s => s.Name == AdminAccess.GrantingProvider))
            logger.LogWarning(
                "Google sign-in isn't configured (Authentication:Google:ClientId and ClientSecret), so nobody can be granted Admin. Existing Admins can still sign in."
            );
        if (!scope.ServiceProvider.GetRequiredService<EmailSettings>().SmtpConfigured)
            logger.LogWarning(
                "No email provider is configured (Email:From and Email:Smtp:Host). Account emails won't be sent; only in Development are they written to the console."
            );
    }
}

/// <summary>Identity's email sender: words each account email and hands it to the configured
/// transport (SMTP, or the unsent fallback).</summary>
internal sealed class IdentityEmailSender(IEmailTransport transport) : IEmailSender<MtuUser>
{
    public Task SendConfirmationLinkAsync(MtuUser user, string email, string confirmationLink) =>
        transport.SendAsync(AccountEmails.ConfirmEmail(email, confirmationLink));

    public Task SendPasswordResetLinkAsync(MtuUser user, string email, string resetLink) =>
        transport.SendAsync(AccountEmails.ResetPassword(email, resetLink));

    public Task SendPasswordResetCodeAsync(MtuUser user, string email, string resetCode) =>
        transport.SendAsync(AccountEmails.ResetCode(email, resetCode));
}
