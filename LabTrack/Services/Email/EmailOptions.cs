namespace LabTrack.Services.Email;

/// <summary>
/// Email copies of important notifications, sent through Gmail (or any SMTP server).
/// appsettings.json "Email" holds everything except the secrets. Keep UserName and Password out of GitHub:
///   dotnet user-secrets set "Email:UserName" "yourlab@gmail.com" --project LabTrack
///   dotnet user-secrets set "Email:Password" "abcd efgh ijkl mnop" --project LabTrack   (a Gmail App Password)
///   dotnet user-secrets set "Email:Enabled" "true" --project LabTrack
/// </summary>
public class EmailOptions
{
    public const string Section = "Email";

    /// <summary>Off until the Gmail account is set up. The bell works either way.</summary>
    public bool Enabled { get; set; }

    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;

    /// <summary>STARTTLS (Gmail needs it). Only a local test server would turn it off.</summary>
    public bool UseSsl { get; set; } = true;

    /// <summary>The Gmail address that sends the emails (a secret: user-secrets).</summary>
    public string? UserName { get; set; }

    /// <summary>A 16-letter Gmail App Password, never the normal Gmail password (a secret: user-secrets).</summary>
    public string? Password { get; set; }

    /// <summary>The From address. Empty = UserName (Gmail rewrites any other address anyway).</summary>
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "LabTrack";

    /// <summary>
    /// Where people open LabTrack, for the "Open LabTrack" button, e.g. "https://localhost:7043".
    /// Empty = the emails have no button.
    /// </summary>
    public string? SiteUrl { get; set; }
}
