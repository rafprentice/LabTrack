using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Email;

/// <summary>Hands one email to the mail server (swapped for a fake in tests).</summary>
public interface IMailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Gmail SMTP (smtp.gmail.com:587, STARTTLS, App Password) with the built-in System.Net.Mail.</summary>
public sealed class SmtpMailTransport : IMailTransport
{
    private readonly IOptionsMonitor<EmailOptions> _options;

    public SmtpMailTransport(IOptionsMonitor<EmailOptions> options) => _options = options;

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var o = _options.CurrentValue;
        var problem = EmailRules.ConfigProblem(o);
        if (problem is not null) throw new InvalidOperationException(problem);

        using var mail = new MailMessage
        {
            From = new MailAddress(EmailRules.From(o), o.FromName),
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.Text,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        mail.To.Add(new MailAddress(message.ToAddress, message.ToName));
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.Html, Encoding.UTF8, "text/html"));
        mail.Headers.Add("Auto-Submitted", "auto-generated"); // no out-of-office replies

        using var client = new SmtpClient(o.Host, o.Port)
        {
            EnableSsl = o.UseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(o.UserName, o.Password),
            Timeout = 30_000
        };
        await client.SendMailAsync(mail, ct);
    }
}
