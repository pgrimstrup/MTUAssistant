using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using MTU.Core.Data;

namespace MTU.Core.Auth;

/// <summary>Who gets the Admin role. Admin is the only role, and every GM page needs it. The role is
/// granted to an account whose email is in the configured admin list (Authentication:AdminEmails),
/// and only when it signs in with Google and Google reports that email as verified: a password
/// account or another provider never earns it, whatever email it claims.</summary>
public static class AdminAccess
{
    public const string RoleName = "Admin";

    /// <summary>The authorization policy every GM page, API endpoint and the Blazor hub need.</summary>
    public const string PolicyName = "Admin";

    /// <summary>The external provider whose verified email grants Admin.</summary>
    public const string GrantingProvider = "Google";

    /// <summary>True when an external sign-in should make the account an Admin: the provider is
    /// Google, Google verified the email, the email is in the admin list, and it is the account's own
    /// email (so a Google login linked to some other account grants nothing).</summary>
    public static bool ShouldGrant(
        string provider,
        string? providerEmail,
        bool providerEmailVerified,
        string? accountEmail,
        IEnumerable<string> adminEmails
    ) =>
        string.Equals(provider, GrantingProvider, StringComparison.Ordinal)
        && providerEmailVerified
        && !string.IsNullOrWhiteSpace(providerEmail)
        && string.Equals(providerEmail, accountEmail, StringComparison.OrdinalIgnoreCase)
        && IsAdminEmail(providerEmail, adminEmails);

    public static bool IsAdminEmail(string? email, IEnumerable<string> adminEmails) =>
        !string.IsNullOrWhiteSpace(email)
        && adminEmails.Any(a =>
            string.Equals(a.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>Grants Admin after a Google sign-in that <see cref="ShouldGrant"/> accepts. Returns
    /// true when the role was added, so the caller signs in with the new role in the cookie.</summary>
    public static async Task<bool> GrantIfEligibleAsync(
        UserManager<MtuUser> users,
        MtuUser user,
        string provider,
        ClaimsPrincipal providerPrincipal,
        IEnumerable<string> adminEmails
    )
    {
        var email = providerPrincipal.FindFirstValue(ClaimTypes.Email);
        var verified = ExternalEmail.IsVerified(provider, providerPrincipal);
        if (!ShouldGrant(provider, email, verified, user.Email, adminEmails))
            return false;
        if (await users.IsInRoleAsync(user, RoleName))
            return false;
        var result = await users.AddToRoleAsync(user, RoleName);
        return result.Succeeded;
    }

    /// <summary>Runs at startup: creates the Admin role, and takes it away from any account whose
    /// email is no longer in the admin list. Changing that account's security stamp signs it out
    /// everywhere within a minute. Returns the emails that lost the role.</summary>
    public static async Task<IReadOnlyList<string>> SeedAsync(
        RoleManager<IdentityRole> roles,
        UserManager<MtuUser> users,
        IEnumerable<string> adminEmails
    )
    {
        if (!await roles.RoleExistsAsync(RoleName))
        {
            var created = await roles.CreateAsync(new IdentityRole(RoleName));
            if (!created.Succeeded)
                throw new InvalidOperationException(
                    "Could not create the Admin role: "
                        + string.Join("; ", created.Errors.Select(e => e.Description))
                );
        }
        var revoked = new List<string>();
        foreach (var user in await users.GetUsersInRoleAsync(RoleName))
        {
            if (IsAdminEmail(user.Email, adminEmails))
                continue;
            await users.RemoveFromRoleAsync(user, RoleName);
            await users.UpdateSecurityStampAsync(user);
            revoked.Add(user.Email ?? user.Id);
        }
        return revoked;
    }
}
