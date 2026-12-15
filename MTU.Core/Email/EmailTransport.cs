using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;

namespace MTU.Core.Email;

/// <summary>One email: a plain-text body and an HTML body carrying the same content.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody, string HtmlBody);

/// <summary>Sends account emails (confirmation and password-reset links). The provider is chosen
/// by configuration: <see cref="SmtpEmailTransport"/> when an SMTP host is set, otherwise
/// <see cref="UnsentEmailTransport"/>.</summary>
public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>The "Email" configuration section. Keep the password in user secrets or an environment
/// variable (Email__Smtp__Password), never in appsettings.json.</summary>
public sealed class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>The sender address, which must be one the provider lets you send from (usually on a
    /// domain whose SPF and DKIM records you have set up).</summary>
    public string From { get; set; } = "";
    public string FromName { get; set; } = "MTU Assistant";
    public SmtpSettings Smtp { get; set; } = new();

    /// <summary>True when there is enough to send real mail.</summary>
    public bool SmtpConfigured =>
        !string.IsNullOrWhiteSpace(Smtp.Host) && !string.IsNullOrWhiteSpace(From);
}

public sealed class SmtpSettings
{
    public string Host { get; set; } = "";

    /// <summary>587 with STARTTLS is the usual submission port. System.Net.Mail can't do the
    /// implicit TLS of port 465.</summary>
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
}

public static class EmailTransports
{
    /// <summary>The transport for the settings: SMTP when it is configured, otherwise the unsent
    /// fallback. Pass a console only in Development, because it is shown live account links.</summary>
    public static IEmailTransport Create(
        EmailSettings settings,
        ILoggerFactory loggers,
        TextWriter? developmentConsole
    ) =>
        settings.SmtpConfigured
            ? new SmtpEmailTransport(settings)
            : new UnsentEmailTransport(
                loggers.CreateLogger<UnsentEmailTransport>(),
                developmentConsole
            );
}

/// <summary>Sends mail through any SMTP relay (Brevo, Mailjet, Resend, Gmail, your host's server).</summary>
public sealed class SmtpEmailTransport(EmailSettings settings) : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        using var mail = new MailMessage
        {
            From = new MailAddress(settings.From, settings.FromName),
            Subject = message.Subject,
            Body = message.TextBody,
            IsBodyHtml = false,
        };
        mail.To.Add(message.To);
        mail.AlternateViews.Add(
            AlternateView.CreateAlternateViewFromString(
                message.HtmlBody,
                System.Text.Encoding.UTF8,
                "text/html"
            )
        );
        using var client = new SmtpClient(settings.Smtp.Host, settings.Smtp.Port)
        {
            EnableSsl = settings.Smtp.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };
        if (!string.IsNullOrEmpty(settings.Smtp.UserName))
            client.Credentials = new NetworkCredential(
                settings.Smtp.UserName,
                settings.Smtp.Password
            );
        await client.SendMailAsync(mail, cancellationToken);
    }
}

/// <summary>The fallback when no email provider is configured. It logs only the subject, because a
/// link or code in an email is as good as a password and logs are kept (on Windows, warnings also
/// go to the Application event log, in Development too). In Development the message is written
/// straight to the console, bypassing logging, so accounts can still be confirmed and passwords
/// reset. Elsewhere it is discarded.</summary>
public sealed class UnsentEmailTransport(
    ILogger<UnsentEmailTransport> logger,
    TextWriter? developmentConsole
) : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        // Never give the logger the recipient or body, at any level.
        logger.LogWarning(
            "No email provider is configured, so this email was not sent: {Subject}",
            message.Subject
        );
        if (developmentConsole is null)
            return;

        var text =
            $"--- Unsent email (Development only) ---\nTo: {message.To}\nSubject: {message.Subject}\n{message.TextBody}\n---\n";
        await developmentConsole.WriteAsync(text.AsMemory(), cancellationToken);
    }
}
