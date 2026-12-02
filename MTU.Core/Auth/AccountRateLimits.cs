namespace MTU.Core.Auth;

/// <summary>Which requests the account rate limits apply to. Only form posts are limited: a
/// sign-in or 2FA attempt (on top of the per-account lockout, this stops one address trying many
/// accounts) and anything that sends an email (so the forms can't be used to spam an inbox).</summary>
public static class AccountRateLimits
{
    public enum Bucket
    {
        None,
        SignIn,
        Email,
    }

    /// <summary>Sign-in attempts allowed per client address per window.</summary>
    public const int SignInPermits = 10;
    public static readonly TimeSpan SignInWindow = TimeSpan.FromMinutes(5);

    /// <summary>Email-sending requests allowed per client address per window.</summary>
    public const int EmailPermits = 5;
    public static readonly TimeSpan EmailWindow = TimeSpan.FromMinutes(15);

    private static readonly string[] SignInPaths =
    [
        "/Account/Login",
        "/Account/LoginWith2fa",
        "/Account/LoginWithRecoveryCode",
        "/Account/PerformExternalLogin",
    ];

    private static readonly string[] EmailPaths =
    [
        "/Account/Register",
        "/Account/ForgotPassword",
        "/Account/ResendEmailConfirmation",
        "/Account/ExternalLogin",
        "/Account/Manage/Email",
    ];

    public static Bucket For(string method, string? path)
    {
        if (!string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) || path is null)
            return Bucket.None;
        var trimmed = path.TrimEnd('/');
        if (SignInPaths.Any(p => string.Equals(p, trimmed, StringComparison.OrdinalIgnoreCase)))
            return Bucket.SignIn;
        if (EmailPaths.Any(p => string.Equals(p, trimmed, StringComparison.OrdinalIgnoreCase)))
            return Bucket.Email;
        return Bucket.None;
    }
}
