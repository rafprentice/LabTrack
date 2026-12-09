using System.Net.Mail;

namespace LabTrack.Services.Email;

/// <summary>Who gets an email, and how problems are explained (no network code, unit tested).</summary>
public static class EmailRules
{
    /// <summary>Test domains nobody can receive mail at (the demo accounts use labtrack.local).</summary>
    private static readonly string[] NoMailSuffixes = [".local", ".localhost", ".test", ".example", ".invalid", ".internal"];
    private static readonly string[] NoMailDomains = ["example.com", "example.org", "example.net", "localhost"];

    /// <summary>A real-looking address at a domain that can receive mail.</summary>
    public static bool CanDeliver(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        if (!MailAddress.TryCreate(address.Trim(), out var parsed)) return false;
        var host = parsed.Host.ToLowerInvariant();
        if (!host.Contains('.') && host != "localhost") return false;
        return !NoMailDomains.Contains(host) && !NoMailSuffixes.Any(host.EndsWith);
    }

    /// <summary>What's missing before emails can go out; null = ready (or email is off).</summary>
    public static string? ConfigProblem(EmailOptions o)
    {
        if (!o.Enabled) return null;
        if (string.IsNullOrWhiteSpace(o.Host) || o.Port is <= 0 or > 65535) return "Email:Host or Email:Port is not set.";
        if (string.IsNullOrWhiteSpace(o.UserName) || string.IsNullOrWhiteSpace(o.Password))
            return "Email is on, but Email:UserName or Email:Password is missing. Run scripts\\setup-email.ps1 again.";
        if (!MailAddress.TryCreate(From(o), out _)) return "Email:FromAddress (or Email:UserName) is not a valid email address.";
        return null;
    }

    public static string From(EmailOptions o) =>
        string.IsNullOrWhiteSpace(o.FromAddress) ? (o.UserName ?? string.Empty).Trim() : o.FromAddress.Trim();

    /// <summary>"https://site" + "/Student/Requests/12"; null when SiteUrl isn't set or the path isn't a page of this app.</summary>
    public static string? Link(string? siteUrl, string? path)
    {
        if (string.IsNullOrWhiteSpace(siteUrl) || string.IsNullOrEmpty(path) || path[0] != '/' || (path.Length > 1 && (path[1] == '/' || path[1] == '\\')))
            return null;
        if (!Uri.TryCreate(siteUrl.Trim(), UriKind.Absolute, out var root) || (root.Scheme != Uri.UriSchemeHttps && root.Scheme != Uri.UriSchemeHttp))
            return null;
        return root.GetLeftPart(UriPartial.Authority) + root.AbsolutePath.TrimEnd('/') + path;
    }

    /// <summary>A sentence the Admin can act on, for the common Gmail problems.</summary>
    public static string Explain(Exception error)
    {
        var text = (error.InnerException?.Message is { Length: > 0 } inner ? $"{error.Message} {inner}" : error.Message);
        if (text.Contains("5.7.8", StringComparison.Ordinal) || text.Contains("Username and Password not accepted", StringComparison.OrdinalIgnoreCase)
            || text.Contains("5.7.0", StringComparison.Ordinal) || text.Contains("Authentication", StringComparison.OrdinalIgnoreCase))
            return "Gmail refused the user name or password. Use the Gmail address and a 16-letter App Password (not the normal password), with 2-Step Verification on.";
        if (error is OperationCanceledException or TimeoutException || text.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            return "The mail server did not answer in time. Check the internet connection, Email:Host and Email:Port (587 for Gmail).";
        if (text.Contains("No such host", StringComparison.OrdinalIgnoreCase) || text.Contains("Name or service not known", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Failure sending mail", StringComparison.OrdinalIgnoreCase))
            return $"Couldn't reach the mail server ({Short(text)}). Check the internet connection and Email:Host.";
        if (text.Contains("5.4.5", StringComparison.Ordinal) || text.Contains("limit", StringComparison.OrdinalIgnoreCase))
            return "Gmail's daily sending limit was reached. Emails will work again tomorrow.";
        return Short(text);
    }

    private static string Short(string text) => text.Length <= 200 ? text : text[..200] + "…";
}
