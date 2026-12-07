using System.Security.Claims;
using LabTrack.Data;
using LabTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Notifications;

/// <summary>
/// Admin alerts under the bell: new sign-ups, account changes, equipment and laboratory changes,
/// and reminders sent by the laboratories. Every Admin gets one, except the Admin who did it.
/// </summary>
public interface IAdminAlerts
{
    /// <summary>
    /// Saves the alert for the Admins. <paramref name="message"/> gets the name of the person who did it
    /// (the logged-in user). A problem here is logged and never undoes the change itself.
    /// </summary>
    Task NotifyAsync(NotificationType type, string title, Func<string, string> message, string? link, CancellationToken ct = default);
}

public class AdminAlerts : IAdminAlerts
{
    private readonly ApplicationDbContext _db;
    private readonly IHttpContextAccessor _http;
    private readonly TimeProvider _clock;
    private readonly ILogger<AdminAlerts> _logger;

    public AdminAlerts(ApplicationDbContext db, IHttpContextAccessor http, TimeProvider clock, ILogger<AdminAlerts> logger)
    {
        _db = db;
        _http = http;
        _clock = clock;
        _logger = logger;
    }

    public async Task NotifyAsync(NotificationType type, string title, Func<string, string> message, string? link, CancellationToken ct = default)
    {
        try
        {
            var user = _http.HttpContext?.User;
            var actorId = user?.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;

            var adminRoleId = await _db.Roles.Where(r => r.Name == DbSeeder.AdminRole).Select(r => r.Id).FirstOrDefaultAsync(ct);
            if (adminRoleId is null) return;

            var admins = await _db.UserRoles
                .Where(ur => ur.RoleId == adminRoleId && ur.UserId != actorId)
                .Select(ur => ur.UserId)
                .ToListAsync(ct);
            if (admins.Count == 0) return; // the only Admin did it

            var actorName = actorId is null
                ? "Someone"
                : await _db.Users.Where(u => u.Id == actorId)
                      .Select(u => u.DisplayName != "" ? u.DisplayName : u.Email)
                      .FirstOrDefaultAsync(ct) ?? "Someone";

            var text = AlertText.Fit(message(actorName), 500);
            var now = _clock.GetUtcNow().UtcDateTime;
            foreach (var adminId in admins)
            {
                _db.Notifications.Add(new Notification
                {
                    UserId = adminId,
                    Type = type,
                    Title = AlertText.Fit(title, 120),
                    Message = text,
                    Link = link is { Length: <= 300 } ? link : null,
                    SenderId = actorId,
                    CreatedAt = now
                });
            }
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The change itself is already saved; a missing alert must not turn it into an error page.
            _logger.LogWarning(ex, "Could not save the Admin alert \"{Title}\".", title);
        }
    }
}

/// <summary>Small text helpers for alerts (no database code, unit tested).</summary>
public static class AlertText
{
    /// <summary>Cuts text to the column's length, ending with "…" when it was cut.</summary>
    public static string Fit(string text, int max) =>
        text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

    /// <summary>"1 unit", "5 units".</summary>
    public static string Units(int n) => n == 1 ? "1 unit" : $"{n} units";

    /// <summary>
    /// What changed, e.g. "quantity 5 → 8, condition Good → Needs Repair". Empty when none of the listed values changed.
    /// </summary>
    public static string Changes(params (string Label, string? Before, string? After)[] fields) =>
        string.Join(", ", fields
            .Where(f => !string.Equals(f.Before ?? "", f.After ?? "", StringComparison.Ordinal))
            .Select(f => $"{f.Label} {(string.IsNullOrEmpty(f.Before) ? "(none)" : f.Before)} → {(string.IsNullOrEmpty(f.After) ? "(none)" : f.After)}"));
}
