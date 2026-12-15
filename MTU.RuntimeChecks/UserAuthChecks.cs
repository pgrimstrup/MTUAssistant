using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MTU.Core.Auth;
using MTU.Core.Data;
using MTU.Core.Email;

/// <summary>Sign-in rules: user-auth.dat, who gets Admin, merging external logins, the account
/// rate limits and the account emails. The web wiring (cookies, fallback policy, pages) isn't
/// covered here; see ARCHITECTURE.md (Authentication).</summary>
public static class UserAuthChecks
{
    private static readonly string[] Admins = ["gm@example.com"];

    public static async Task RunAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        // Who gets Admin.
        Check(
            AdminAccess.ShouldGrant("Google", "GM@example.com", true, "gm@example.com", Admins),
            "A verified Google sign-in with a listed email grants Admin, ignoring case"
        );
        Check(
            !AdminAccess.ShouldGrant("Google", "gm@example.com", false, "gm@example.com", Admins),
            "An unverified Google email never grants Admin"
        );
        Check(
            !AdminAccess.ShouldGrant("Microsoft", "gm@example.com", true, "gm@example.com", Admins)
                && !AdminAccess.ShouldGrant(
                    "Apple",
                    "gm@example.com",
                    true,
                    "gm@example.com",
                    Admins
                ),
            "Only Google grants Admin"
        );
        Check(
            !AdminAccess.ShouldGrant("Google", "gm@example.com", true, "other@example.com", Admins),
            "A Google login linked to an account with another email grants nothing"
        );
        Check(
            !AdminAccess.ShouldGrant(
                "Google",
                "player@example.com",
                true,
                "player@example.com",
                Admins
            ) && !AdminAccess.ShouldGrant("Google", "gm@example.com", true, "gm@example.com", []),
            "An email outside the admin list never grants Admin"
        );

        // Sessions: remembered across browser and app restarts, for about a day.
        Check(
            IdentitySettings.StaySignedIn
                && IdentitySettings.SessionLifetime == TimeSpan.FromHours(24),
            "A sign-in is remembered by the browser and lasts 24 hours"
        );

        // Verified emails.
        Check(
            ExternalEmail.IsVerified("Google", Principal("a@example.com", "true"))
                && ExternalEmail.IsVerified("Google", Principal("a@example.com", "True"))
                && ExternalEmail.IsVerified("Apple", Principal("a@example.com", "true")),
            "Google and Apple report a verified email"
        );
        Check(
            !ExternalEmail.IsVerified("Google", Principal("a@example.com", "false"))
                && !ExternalEmail.IsVerified("Google", Principal("a@example.com", null))
                && !ExternalEmail.IsVerified("Google", Principal(null, "true"))
                && !ExternalEmail.IsVerified("Microsoft", Principal("a@example.com", "true")),
            "A missing, false or Microsoft verification is not trusted"
        );

        // Rate limits.
        Check(
            AccountRateLimits.For("POST", "/Account/Login") == AccountRateLimits.Bucket.SignIn
                && AccountRateLimits.For("post", "/account/loginwith2fa/")
                    == AccountRateLimits.Bucket.SignIn
                && AccountRateLimits.For("POST", "/Account/PerformExternalLogin")
                    == AccountRateLimits.Bucket.SignIn,
            "Sign-in and 2FA posts are rate limited"
        );
        Check(
            AccountRateLimits.For("POST", "/Account/ForgotPassword")
                == AccountRateLimits.Bucket.Email
                && AccountRateLimits.For("POST", "/Account/ResendEmailConfirmation")
                    == AccountRateLimits.Bucket.Email
                && AccountRateLimits.For("POST", "/Account/Register")
                    == AccountRateLimits.Bucket.Email,
            "Posts that send email are rate limited"
        );
        Check(
            AccountRateLimits.For("GET", "/Account/Login") == AccountRateLimits.Bucket.None
                && AccountRateLimits.For("POST", "/api/map/overview")
                    == AccountRateLimits.Bucket.None
                && AccountRateLimits.For("POST", null) == AccountRateLimits.Bucket.None,
            "Pages, GETs and other posts aren't rate limited"
        );

        // Account emails: links arrive HTML-encoded, the text body gets the real link.
        var mail = AccountEmails.ConfirmEmail(
            "a@example.com",
            "https://mtu.example/Account/ConfirmEmail?userId=1&amp;code=x"
        );
        Check(
            mail.To == "a@example.com"
                && mail.TextBody.Contains(
                    "https://mtu.example/Account/ConfirmEmail?userId=1&code=x",
                    StringComparison.Ordinal
                )
                && mail.HtmlBody.Contains(
                    "href=\"https://mtu.example/Account/ConfirmEmail?userId=1&amp;code=x\"",
                    StringComparison.Ordinal
                ),
            "Account emails carry the decoded link as text and an encoded link as HTML"
        );
        Check(
            AccountEmails.ResetCode("a@example.com", "<12>").HtmlBody.Contains("&lt;12&gt;"),
            "Reset codes are HTML-encoded"
        );
        Check(
            EmailTransports.Create(new EmailSettings(), NullLoggerFactory.Instance, null)
                is UnsentEmailTransport
                && EmailTransports.Create(
                    new EmailSettings { Smtp = { Host = "smtp.example.com" } },
                    NullLoggerFactory.Instance,
                    null
                ) is UnsentEmailTransport
                && EmailTransports.Create(
                    new EmailSettings
                    {
                        From = "mtu@example.com",
                        Smtp = { Host = "smtp.example.com" },
                    },
                    NullLoggerFactory.Instance,
                    null
                ) is SmtpEmailTransport,
            "Mail goes through SMTP only when a host and sender are set, and is unsent otherwise"
        );
        await UnsentEmailsAsync();

        await UserAuthFileAsync();
        Console.WriteLine(
            "Sign-in checks passed: user-auth.dat, Admin grants and revocation, verified emails, external login merging, rate limits and account emails."
        );
    }

    /// <summary>Links, codes and recipients never reach logging, at any level, in either mode. Only
    /// a development console is shown them.</summary>
    private static async Task UnsentEmailsAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        const string recipient = "someone@example.com";
        const string marker = "PRIVATE-MARKER";
        var link = "https://mtu.example/Account/Link?userId=1&amp;code=" + marker;
        EmailMessage[] messages =
        [
            AccountEmails.ConfirmEmail(recipient, link),
            AccountEmails.ResetPassword(recipient, link),
            AccountEmails.ResetCode(recipient, marker),
        ];
        foreach (var message in messages)
        foreach (var development in new[] { false, true })
        {
            using var logged = new CapturedLog();
            using var loggers = LoggerFactory.Create(logging =>
                logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logged)
            );
            using var console = new StringWriter();
            await EmailTransports
                .Create(new EmailSettings(), loggers, development ? console : null)
                .SendAsync(message);

            var log = string.Join("\n", logged.Entries);
            Check(
                log.Contains(message.Subject, StringComparison.Ordinal)
                    && !log.Contains(marker, StringComparison.Ordinal)
                    && !log.Contains(recipient, StringComparison.Ordinal),
                "An unsent email logs its subject, never its recipient, link or code"
            );
            var shown = console.ToString();
            Check(
                development
                    ? shown.Contains(recipient, StringComparison.Ordinal)
                        && shown.Contains(message.TextBody, StringComparison.Ordinal)
                    : shown.Length == 0,
                "An unsent email is shown only on a development console"
            );
        }
    }

    /// <summary>Records what a log provider could keep: the formatted text and each structured
    /// value.</summary>
    private sealed class CapturedLog : ILoggerProvider, ILogger
    {
        public List<string> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            Entries.Add(state.ToString() ?? "");
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            Entries.Add(formatter(state, exception));
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
                Entries.AddRange(values.Select(value => value.Value?.ToString() ?? ""));
        }

        public void Dispose() { }
    }

    private static async Task UserAuthFileAsync()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }

        var directory = Path.Combine(
            Path.GetTempPath(),
            "mtu-auth-checks-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        var paths = new MtuDataPaths(directory);
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<UserAuthDbContext>(o =>
                o.UseSqlite(MtuDataPaths.ConnectionString(paths.UserAuthPath))
            );
            services
                .AddIdentityCore<MtuUser>(IdentitySettings.Apply)
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<UserAuthDbContext>();
            await using var provider = services.BuildServiceProvider();

            // The file: created at the baseline, the model as the app builds it has no
            // unmigrated changes, and an up-to-date file is left alone.
            await using (var scope = provider.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<UserAuthDbContext>();
                db.MigrateIfNeeded();
                Check(File.Exists(paths.UserAuthPath), "MigrateIfNeeded creates user-auth.dat");
                Check(
                    !db.Database.HasPendingModelChanges(),
                    "The Identity model as the app configures it matches the UserAuth migrations"
                );
                Check(
                    db.Database.GetAppliedMigrations().First().EndsWith("_UserAuthBaseline"),
                    "user-auth.dat starts from the UserAuthBaseline migration"
                );
            }
            SqliteConnection.ClearAllPools();
            var before = await File.ReadAllBytesAsync(paths.UserAuthPath);
            await using (var scope = provider.CreateAsyncScope())
                scope.ServiceProvider.GetRequiredService<UserAuthDbContext>().MigrateIfNeeded();
            SqliteConnection.ClearAllPools();
            var after = await File.ReadAllBytesAsync(paths.UserAuthPath);
            Check(
                before.SequenceEqual(after) && !File.Exists(paths.UserAuthPath + "-wal"),
                "An up-to-date user-auth.dat is left unchanged, with no write-ahead log"
            );

            await using (var scope = provider.CreateAsyncScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<MtuUser>>();
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                await AdminAccess.SeedAsync(roles, users, Admins);
                Check(
                    await roles.RoleExistsAsync(AdminAccess.RoleName),
                    "Startup creates the Admin role"
                );

                // A new verified Google account is created confirmed and granted Admin.
                var google = Principal("gm@example.com", "true");
                var login = new UserLoginInfo("Google", "google-gm", "Google");
                var created = await ExternalAccounts.FindOrCreateAsync(users, login, google);
                Check(
                    created.Outcome == ExternalAccounts.Outcome.Created
                        && created.User!.EmailConfirmed
                        && created.User.UserName == "gm@example.com"
                        && !await users.HasPasswordAsync(created.User),
                    "A verified Google sign-in creates a confirmed account with no password"
                );
                var gmUser = created.User!;
                Check(
                    await AdminAccess.GrantIfEligibleAsync(users, gmUser, "Google", google, Admins)
                        && await users.IsInRoleAsync(gmUser, AdminAccess.RoleName),
                    "The listed email becomes Admin after a verified Google sign-in"
                );
                Check(
                    !await AdminAccess.GrantIfEligibleAsync(
                        users,
                        gmUser,
                        "Google",
                        google,
                        Admins
                    ),
                    "Granting Admin twice does nothing"
                );
                var again = await ExternalAccounts.FindOrCreateAsync(users, login, google);
                Check(
                    again.Outcome == ExternalAccounts.Outcome.ExistingLogin
                        && again.User!.Id == gmUser.Id,
                    "The same Google login finds the same account"
                );

                // A provider without a verified email can't create or merge an account.
                var microsoft = await ExternalAccounts.FindOrCreateAsync(
                    users,
                    new UserLoginInfo("Microsoft", "ms-gm", "Microsoft"),
                    Principal("gm@example.com", "true")
                );
                Check(
                    microsoft.Outcome == ExternalAccounts.Outcome.NeedsEmail
                        && (await users.GetLoginsAsync(gmUser)).Count == 1,
                    "A Microsoft sign-in is not merged by email"
                );

                // A confirmed password account gets the Google login added and keeps its password.
                var player = new MtuUser
                {
                    UserName = "player@example.com",
                    Email = "player@example.com",
                    EmailConfirmed = true,
                };
                Check(
                    (await users.CreateAsync(player, "correct horse battery")).Succeeded,
                    "A password account can be created"
                );
                var linked = await ExternalAccounts.FindOrCreateAsync(
                    users,
                    new UserLoginInfo("Google", "google-player", "Google"),
                    Principal("Player@Example.com", "true")
                );
                Check(
                    linked.Outcome == ExternalAccounts.Outcome.Linked
                        && linked.User!.Id == player.Id
                        && await users.HasPasswordAsync(player)
                        && (await users.GetLoginsAsync(player)).Count == 1,
                    "A verified Google login merges into the confirmed account with the same email"
                );
                Check(
                    !await AdminAccess.GrantIfEligibleAsync(
                        users,
                        player,
                        "Google",
                        Principal("player@example.com", "true"),
                        Admins
                    ),
                    "An email outside the admin list isn't granted Admin"
                );

                // An unconfirmed account with the same email is taken over clean.
                var squatter = new MtuUser
                {
                    UserName = "owner@example.com",
                    Email = "owner@example.com",
                };
                await users.CreateAsync(squatter, "squatters password");
                await users.AddLoginAsync(
                    squatter,
                    new UserLoginInfo("Microsoft", "ms-squatter", "Microsoft")
                );
                var stamp = squatter.SecurityStamp;
                var claimed = await ExternalAccounts.FindOrCreateAsync(
                    users,
                    new UserLoginInfo("Google", "google-owner", "Google"),
                    Principal("owner@example.com", "true")
                );
                var owner = await users.FindByIdAsync(squatter.Id);
                var ownerLogins = await users.GetLoginsAsync(owner!);
                Check(
                    claimed.Outcome == ExternalAccounts.Outcome.Linked
                        && owner!.EmailConfirmed
                        && !await users.HasPasswordAsync(owner)
                        && ownerLogins.Count == 1
                        && ownerLogins[0].LoginProvider == "Google"
                        && owner.SecurityStamp != stamp,
                    "A verified sign-in takes over an unconfirmed account, removing its password and other logins"
                );

                // Startup takes Admin away from an email no longer listed.
                var gmStamp = gmUser.SecurityStamp;
                var revoked = await AdminAccess.SeedAsync(roles, users, ["someone@example.com"]);
                var gm = await users.FindByEmailAsync("gm@example.com");
                Check(
                    revoked.SequenceEqual(["gm@example.com"])
                        && !await users.IsInRoleAsync(gm!, AdminAccess.RoleName)
                        && gm!.SecurityStamp != gmStamp,
                    "Startup removes Admin from an unlisted email and signs it out"
                );
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException) { }
        }
    }

    private static ClaimsPrincipal Principal(string? email, string? verified)
    {
        var identity = new ClaimsIdentity("test");
        if (email is not null)
            identity.AddClaim(new Claim(ClaimTypes.Email, email));
        if (verified is not null)
            identity.AddClaim(new Claim(ExternalEmail.VerifiedClaimType, verified));
        return new ClaimsPrincipal(identity);
    }
}
