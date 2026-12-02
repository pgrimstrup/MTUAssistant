using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;

namespace MTU.Core.Email;

/// <summary>One email: a plain-text body and an HTML body carrying the same content.</summary>
public sealed record EmailMessage(string To, string Subject, string TextBody, string HtmlBody);

/// <summary>Sends account emails (confirmation and password-reset links). The provider is chosen
/// by configuration: <see cref="SmtpEmailTransport"/> when an SMTP host is set, otherwise
/// <see cref="LoggingEmailTransport"/>.</summary>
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
    /// <summary>The transport for the settings: SMTP when it is configured, otherwise the logging
    /// fallback.</summary>
    public static IEmailTransport Create(EmailSettings settings, ILoggerFactory loggers) =>
        settings.SmtpConfigured
            ? new SmtpEmailTransport(settings)
            : new LoggingEmailTransport(loggers.CreateLogger<LoggingEmailTransport>());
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

/// <summary>The fallback when no email provider is configured: writes each message, link
/// included, to the log (the console when run from Visual Studio) instead of sending it, so
/// accounts can still be confirmed and passwords reset during development.</summary>
public sealed class LoggingEmailTransport(ILogger<LoggingEmailTransport> logger) : IEmailTransport
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        logger.LogWarning(
            "No email provider is configured, so this email was logged instead of sent.\nTo: {To}\nSubject: {Subject}\n{Body}",
            message.To,
            message.Subject,
            message.TextBody
        );
        return Task.CompletedTask;
    }
}
