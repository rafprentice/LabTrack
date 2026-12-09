using LabTrack.Data;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Email;

/// <summary>
/// Emails a copy of the notifications that matter most (approved, not approved, cancelled by the lab, expired,
/// the 8:00 PM return reminder, overdue, account approved). The bell still gets every notification.
/// Never throws: a problem with email must not undo or block what the user did.
/// </summary>
public interface INotificationMailer
{
    /// <summary>Call after SaveChanges. <paramref name="code"/> is shown big (the pick-up code in "Request approved").</summary>
    Task CopyAsync(Notification notification, string? code = null, CancellationToken ct = default);

    Task CopyAsync(IReadOnlyCollection<Notification> notifications, CancellationToken ct = default);
}

public sealed class NotificationMailer : INotificationMailer
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailQueue _queue;
    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly IOptions<PrivacyOptions> _privacy;
    private readonly ILogger<NotificationMailer> _log;

    public NotificationMailer(ApplicationDbContext db, IEmailQueue queue, IOptionsMonitor<EmailOptions> options,
        IOptions<PrivacyOptions> privacy, ILogger<NotificationMailer> log)
    {
        _db = db;
        _queue = queue;
        _options = options;
        _privacy = privacy;
        _log = log;
    }

    public Task CopyAsync(Notification notification, string? code = null, CancellationToken ct = default) =>
        SendAsync([(notification, code)], ct);

    public Task CopyAsync(IReadOnlyCollection<Notification> notifications, CancellationToken ct = default) =>
        SendAsync(notifications.Select(n => (n, (string?)null)).ToList(), ct);

    private async Task SendAsync(IReadOnlyList<(Notification Note, string? Code)> list, CancellationToken ct)
    {
        var o = _options.CurrentValue;
        if (!o.Enabled || list.Count == 0) return;
        try
        {
            if (EmailRules.ConfigProblem(o) is string problem)
            {
                _log.LogWarning("Email copies skipped: {Problem}", problem);
                return;
            }

            var ids = list.Select(x => x.Note.UserId).Distinct().ToList();
            var users = await _db.Users
                .Where(u => ids.Contains(u.Id))
                .Select(u => new { u.Id, u.Email, u.DisplayName })
                .ToListAsync(ct);
            var studentRoleId = await _db.Roles.Where(r => r.Name == DbSeeder.StudentRole).Select(r => r.Id).FirstOrDefaultAsync(ct);
            var students = studentRoleId is null
                ? []
                : await _db.UserRoles.Where(ur => ur.RoleId == studentRoleId && ids.Contains(ur.UserId)).Select(ur => ur.UserId).ToListAsync(ct);

            foreach (var (note, code) in list)
            {
                var user = users.FirstOrDefault(u => u.Id == note.UserId);
                if (user is null || !EmailRules.CanDeliver(user.Email)) continue;

                var path = NotificationLinks.Resolve(note.Link, note.BorrowRequestId, students.Contains(user.Id))
                           ?? (note.Type == NotificationType.AccountUpdate ? "/Identity/Account/Login" : "/Notifications");
                var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email! : user.DisplayName;
                var isStudent = students.Contains(user.Id);
                var (subject, html, text) = EmailTemplate.Build(new EmailContent(
                    isStudent ? EmailTemplate.FirstName(name) : name, note.Title, note.Message, EmailRules.Link(o.SiteUrl, path),
                    note.Type == NotificationType.AccountUpdate ? "Log in to LabTrack" : "Open in LabTrack",
                    _privacy.Value.SchoolName,
                    code is null ? null : Borrowing.ReturnCheckRules.FormatCode(code), code is null ? null : "Pick-up code",
                    note.BorrowRequestId is int requestId ? BorrowRequest.FormatReference(requestId) : null));

                if (!_queue.TryEnqueue(new EmailMessage(user.Email!, name, subject, html, text)))
                    _log.LogWarning("Email queue is full; skipped \"{Subject}\" to {To}", subject, user.Email);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Couldn't queue email copies of {Count} notifications", list.Count);
        }
    }
}
