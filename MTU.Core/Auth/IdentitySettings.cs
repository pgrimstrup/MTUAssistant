using Microsoft.AspNetCore.Identity;

namespace MTU.Core.Auth;

/// <summary>The account rules, shared by the app and the checks.</summary>
public static class IdentitySettings
{
    public const int MinimumPasswordLength = 12;
    public const int MaxFailedSignIns = 5;
    public static readonly TimeSpan LockoutTime = TimeSpan.FromMinutes(15);

    /// <summary>Every sign-in is remembered by the browser (a persistent cookie), so closing the
    /// browser or restarting the app doesn't ask for it again.</summary>
    public const bool StaySignedIn = true;

    /// <summary>How long a sign-in lasts without the app being used. It is sliding: using the app
    /// in the second half of this time starts it again.</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(24);

    public static void Apply(IdentityOptions options)
    {
        options.User.RequireUniqueEmail = true;
        // The email must be confirmed (by link, or by a provider that verifies it) to sign in.
        options.SignIn.RequireConfirmedAccount = true;
        options.SignIn.RequireConfirmedEmail = true;
        // Length matters more than character classes (NIST SP 800-63B).
        options.Password.RequiredLength = MinimumPasswordLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        // Five wrong passwords or authenticator codes lock the account for 15 minutes.
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = MaxFailedSignIns;
        options.Lockout.DefaultLockoutTimeSpan = LockoutTime;
    }
}
