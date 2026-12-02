using System.Security.Claims;

namespace MTU.Core.Auth;

/// <summary>Whether an external sign-in provider vouches for the email address it returns. Only a
/// verified email may merge the sign-in into an existing account with that email, skip the
/// confirmation email for a new account, or grant Admin.</summary>
public static class ExternalEmail
{
    /// <summary>The claim the Google and Apple handlers are set up to carry: Google's userinfo
    /// "email_verified" (or the older "verified_email"), and the "email_verified" claim in Apple's
    /// ID token.</summary>
    public const string VerifiedClaimType = "email_verified";

    /// <summary>True when the provider says the email is verified. Google and Apple report it;
    /// Microsoft accounts don't, so a Microsoft sign-in is never treated as verified and its user
    /// confirms the email by link like a password account.</summary>
    public static bool IsVerified(string provider, ClaimsPrincipal principal)
    {
        if (provider is not ("Google" or "Apple"))
            return false;
        if (string.IsNullOrWhiteSpace(principal.FindFirstValue(ClaimTypes.Email)))
            return false;
        return principal
            .FindAll(VerifiedClaimType)
            .Any(c => string.Equals(c.Value, "true", StringComparison.OrdinalIgnoreCase));
    }
}
