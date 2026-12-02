using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using MTU.Core.Data;

namespace MTU.Core.Auth;

/// <summary>Finds or creates the account for an external sign-in (Google, Microsoft, Apple), merging
/// it into an existing account that has the same email when the provider verifies that email.</summary>
public static class ExternalAccounts
{
    public enum Outcome
    {
        /// <summary>The account already had this login.</summary>
        ExistingLogin,

        /// <summary>The login was added to the account that has the same email.</summary>
        Linked,

        /// <summary>A new account was created with the verified email, already confirmed.</summary>
        Created,

        /// <summary>The provider gave no verified email, so the person must enter one and confirm
        /// it by link, as for a password account.</summary>
        NeedsEmail,

        Failed,
    }

    public sealed record Result(Outcome Outcome, MtuUser? User, IReadOnlyList<string> Errors)
    {
        public static Result Fail(IdentityResult result) =>
            new(Outcome.Failed, null, result.Errors.Select(e => e.Description).ToList());
    }

    public static async Task<Result> FindOrCreateAsync(
        UserManager<MtuUser> users,
        UserLoginInfo login,
        ClaimsPrincipal providerPrincipal
    )
    {
        var user = await users.FindByLoginAsync(login.LoginProvider, login.ProviderKey);
        if (user is not null)
            return new(Outcome.ExistingLogin, user, []);

        var email = providerPrincipal.FindFirstValue(ClaimTypes.Email);
        if (email is null || !ExternalEmail.IsVerified(login.LoginProvider, providerPrincipal))
            return new(Outcome.NeedsEmail, null, []);

        user = await users.FindByEmailAsync(email);
        if (user is not null)
        {
            if (!user.EmailConfirmed)
            {
                var cleared = await ClaimUnconfirmedAsync(users, user);
                if (!cleared.Succeeded)
                    return Result.Fail(cleared);
            }
            var linked = await users.AddLoginAsync(user, login);
            return linked.Succeeded ? new(Outcome.Linked, user, []) : Result.Fail(linked);
        }

        user = new MtuUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
        };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
            return Result.Fail(created);
        var added = await users.AddLoginAsync(user, login);
        return added.Succeeded ? new(Outcome.Created, user, []) : Result.Fail(added);
    }

    /// <summary>Someone may have registered this email with a password, or an unverified login,
    /// without owning the inbox, hoping the real owner signs in later and inherits an account they
    /// can still get into. The verified owner takes the account over clean: its password, other
    /// logins and authenticator are removed, the email is marked confirmed, and the new security
    /// stamp signs out anyone else.</summary>
    private static async Task<IdentityResult> ClaimUnconfirmedAsync(
        UserManager<MtuUser> users,
        MtuUser user
    )
    {
        if (await users.HasPasswordAsync(user))
        {
            var removed = await users.RemovePasswordAsync(user);
            if (!removed.Succeeded)
                return removed;
        }
        foreach (var other in await users.GetLoginsAsync(user))
        {
            var removed = await users.RemoveLoginAsync(
                user,
                other.LoginProvider,
                other.ProviderKey
            );
            if (!removed.Succeeded)
                return removed;
        }
        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        user.EmailConfirmed = true;
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
            return updated;
        return await users.UpdateSecurityStampAsync(user);
    }
}
