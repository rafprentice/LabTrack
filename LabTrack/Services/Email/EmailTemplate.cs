using System.Net;
using System.Text;

namespace LabTrack.Services.Email;

/// <summary>
/// What one email says (from a notification, or the Admin's test email).
/// GreetName: "Hi {GreetName}," (a student's first name, or an organization's full name).
/// </summary>
public sealed record EmailContent(
    string GreetName,
    string Title,
    string Message,
    string? ButtonUrl,
    string ButtonText,
    string SchoolName,
    string? Highlight = null,
    string? HighlightLabel = null,
    string? Reference = null);

/// <summary>The subject, the HTML and the plain-text version of an email (no network code, unit tested).</summary>
public static class EmailTemplate
{
    public static (string Subject, string Html, string Text) Build(EmailContent c)
    {
        var subject = OneLine(c.Reference is null || c.Title.Contains(c.Reference, StringComparison.Ordinal)
            ? $"{c.Title} | LabTrack"
            : $"{c.Title} · {c.Reference} | LabTrack");
        var hi = string.IsNullOrWhiteSpace(c.GreetName) ? "Hi," : $"Hi {OneLine(c.GreetName)},";

        var text = new StringBuilder()
            .AppendLine(hi).AppendLine()
            .AppendLine(c.Title).AppendLine()
            .AppendLine(c.Message);
        if (c.Highlight is not null) text.AppendLine().AppendLine($"{c.HighlightLabel ?? "Code"}: {c.Highlight}");
        if (c.ButtonUrl is not null) text.AppendLine().AppendLine($"{c.ButtonText}: {c.ButtonUrl}");
        text.AppendLine().AppendLine("--")
            .AppendLine($"LabTrack · {c.SchoolName}")
            .AppendLine("This is an automatic email. You also see it under the bell in LabTrack. Please don't reply.");

        string E(string s) => WebUtility.HtmlEncode(s);
        var html = new StringBuilder();
        html.Append("""<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"></head>""");
        html.Append("""<body style="margin:0;padding:0;background:#e8eef9;font-family:Segoe UI,Arial,sans-serif;color:#334155;">""");
        html.Append("""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#e8eef9;padding:24px 12px;"><tr><td align="center">""");
        html.Append("""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;background:#ffffff;border-radius:16px;overflow:hidden;">""");
        html.Append("""<tr><td style="background:#1d4ed8;padding:18px 28px;color:#ffffff;font-size:18px;font-weight:700;">LabTrack""");
        html.Append($"""<span style="display:block;font-size:12px;font-weight:400;opacity:.85;">{E(c.SchoolName)}</span></td></tr>""");
        html.Append("""<tr><td style="padding:28px;">""");
        html.Append($"""<p style="margin:0 0 12px;font-size:14px;">{E(hi)}</p>""");
        html.Append($"""<h1 style="margin:0 0 12px;font-size:20px;color:#0f172a;">{E(c.Title)}</h1>""");
        html.Append($"""<p style="margin:0 0 16px;font-size:15px;line-height:1.55;">{E(c.Message)}</p>""");
        if (c.Highlight is not null)
        {
            html.Append("""<p style="margin:0 0 16px;padding:12px 16px;border:2px dashed #34d399;border-radius:12px;font-size:13px;">""");
            html.Append($"""{E(c.HighlightLabel ?? "Code")}<br><span style="font-family:Consolas,monospace;font-size:26px;font-weight:700;letter-spacing:4px;color:#065f46;">{E(c.Highlight)}</span></p>""");
        }
        if (c.ButtonUrl is not null)
        {
            html.Append($"""<p style="margin:20px 0 0;"><a href="{E(c.ButtonUrl)}" style="display:inline-block;background:#1d4ed8;color:#ffffff;text-decoration:none;font-weight:600;font-size:14px;padding:11px 20px;border-radius:12px;">{E(c.ButtonText)}</a></p>""");
        }
        html.Append("</td></tr>");
        html.Append("""<tr><td style="padding:16px 28px;border-top:1px solid #e2e8f0;font-size:12px;color:#94a3b8;">""");
        html.Append("This is an automatic email. You also see it under the bell in LabTrack. Please don't reply.");
        html.Append("</td></tr></table></td></tr></table></body></html>");

        return (subject, html.ToString(), text.ToString());
    }

    /// <summary>"Ana Marie Ramos" -> "Ana"; "ana.ramos@gmail.com" -> "ana.ramos".</summary>
    public static string FirstName(string name)
    {
        var first = name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name.Trim();
        return first.Contains('@') ? first[..first.IndexOf('@')] : first;
    }

    /// <summary>Headers can't hold line breaks; Gmail cuts very long subjects anyway.</summary>
    private static string OneLine(string s)
    {
        var line = string.Join(' ', s.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return line.Length <= 150 ? line : line[..150];
    }
}
