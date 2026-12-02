using System.Net;

namespace MTU.Core.Email;

/// <summary>The account emails' wording. Links arrive HTML-encoded, as ASP.NET Core Identity's
/// email sender interface passes them; the text body gets the decoded link.</summary>
public static class AccountEmails
{
    public const string ProductName = "MTU Assistant";

    public static EmailMessage ConfirmEmail(string to, string encodedLink) =>
        Build(
            to,
            $"Confirm your {ProductName} email",
            "Confirm your email address to finish setting up your account.",
            "Confirm email",
            encodedLink,
            "If you didn't create this account, you can ignore this email."
        );

    public static EmailMessage ResetPassword(string to, string encodedLink) =>
        Build(
            to,
            $"Reset your {ProductName} password",
            "Someone asked to reset the password for this account. The link works once and expires in 2 hours.",
            "Reset password",
            encodedLink,
            "If you didn't ask for this, you can ignore this email and your password stays the same."
        );

    public static EmailMessage ResetCode(string to, string code) =>
        new(
            to,
            $"Your {ProductName} reset code",
            $"Your password reset code is {code}. It expires in 2 hours.",
            $"<p>Your password reset code is <strong>{WebUtility.HtmlEncode(code)}</strong>. It expires in 2 hours.</p>"
        );

    private static EmailMessage Build(
        string to,
        string subject,
        string intro,
        string action,
        string encodedLink,
        string footer
    )
    {
        var link = WebUtility.HtmlDecode(encodedLink);
        var text = $"{intro}\n\n{action}: {link}\n\n{footer}\n";
        var html =
            $"<p>{WebUtility.HtmlEncode(intro)}</p>"
            + $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">{WebUtility.HtmlEncode(action)}</a></p>"
            + $"<p style=\"color:#666\">{WebUtility.HtmlEncode(footer)}</p>";
        return new(to, subject, text, html);
    }
}
