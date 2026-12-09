using System.Globalization;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels.Inventory;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Inventory;

/// <summary>
/// Closed days: school holidays (Admin, all labs) and each laboratory's own closed dates and weekly closed days.
/// Request Equipment uses ClosedTodayAsync to stop requests for a closed lab.
/// </summary>
public interface ILabCalendarService
{
    /// <summary>For each of these laboratories that is closed on that date: why ("Rizal Day (school holiday)").</summary>
    Task<IReadOnlyDictionary<int, string>> ClosedReasonsAsync(IReadOnlyCollection<int> laboratoryIds, DateOnly date, CancellationToken ct = default);

    Task<ClosedDaysViewModel> GetPageAsync(UserScope scope, ClosedDayForm? form = null, CancellationToken ct = default);
    Task<ServiceResult> AddAsync(ClosedDayForm form, UserScope scope, CancellationToken ct = default);
    Task<ServiceResult> RemoveAsync(int id, UserScope scope, CancellationToken ct = default);
}

public class LabCalendarService : ILabCalendarService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly IAdminAlerts _alerts;

    public LabCalendarService(ApplicationDbContext db, TimeProvider clock, IAdminAlerts alerts)
    {
        _db = db;
        _clock = clock;
        _alerts = alerts;
    }

    private DateOnly Today => DateOnly.FromDateTime(LocalTime.Now(_clock));

    /// <summary>Labs this user may set closed dates for: all for the Admin, its own for an organization.</summary>
    private IQueryable<Laboratory> LabsFor(UserScope scope) =>
        scope.IsAdmin ? _db.Laboratories : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId);

    public async Task<IReadOnlyDictionary<int, string>> ClosedReasonsAsync(IReadOnlyCollection<int> laboratoryIds, DateOnly date, CancellationToken ct = default)
    {
        if (laboratoryIds.Count == 0) return new Dictionary<int, string>();
        var ids = laboratoryIds.ToList();
        var masks = await _db.Laboratories.Where(l => ids.Contains(l.Id))
            .Select(l => new { l.Id, l.ClosedWeekdays }).ToListAsync(ct);
        var dates = (await _db.ClosedDays
                .Where(c => c.Date == date && (c.LaboratoryId == null || ids.Contains(c.LaboratoryId.Value)))
                .Select(c => new { c.LaboratoryId, c.Date, c.Reason })
                .ToListAsync(ct))
            .Select(c => new ClosedDate(c.LaboratoryId, c.Date, c.Reason)).ToList();

        var result = new Dictionary<int, string>();
        foreach (var lab in masks)
            if (LabCalendarRules.ClosedReason(date, lab.Id, lab.ClosedWeekdays, dates) is string reason)
                result[lab.Id] = reason;
        return result;
    }

    public async Task<ClosedDaysViewModel> GetPageAsync(UserScope scope, ClosedDayForm? form = null, CancellationToken ct = default)
    {
        var today = Today;
        var labs = await LabsFor(scope).OrderBy(l => l.Name).Select(l => new { l.Id, l.Name, l.ClosedWeekdays }).ToListAsync(ct);
        var labIds = labs.Select(l => l.Id).ToList();
        var upcoming = await _db.ClosedDays
            .Where(c => c.Date >= today && (c.LaboratoryId == null || labIds.Contains(c.LaboratoryId.Value)))
            .OrderBy(c => c.Date)
            .Select(c => new { c.Id, c.LaboratoryId, c.Date, c.Reason })
            .ToListAsync(ct);

        return new ClosedDaysViewModel
        {
            IsAdmin = scope.IsAdmin,
            Today = today,
            SchoolHolidays = upcoming.Where(c => c.LaboratoryId is null)
                .Select(c => new ClosedDayRow(c.Id, c.Date, c.Reason, scope.IsAdmin)).ToList(),
            Labs = labs.Select(l => new ClosedDaysLab(l.Id, l.Name, LabCalendarRules.DescribeWeekdays(l.ClosedWeekdays),
                    upcoming.Where(c => c.LaboratoryId == l.Id).Select(c => new ClosedDayRow(c.Id, c.Date, c.Reason, true)).ToList()))
                .ToList(),
            Form = form ?? new ClosedDayForm { Date = today.AddDays(1), LaboratoryId = scope.IsAdmin ? null : labs.FirstOrDefault()?.Id }
        };
    }

    public async Task<ServiceResult> AddAsync(ClosedDayForm form, UserScope scope, CancellationToken ct = default)
    {
        // A school holiday is the Admin's; a lab's date needs a lab this user manages.
        string? labName = null;
        if (form.LaboratoryId is int labId)
        {
            labName = await LabsFor(scope).Where(l => l.Id == labId).Select(l => l.Name).FirstOrDefaultAsync(ct);
            if (labName is null) return ServiceResult.Fail("LaboratoryId", "Choose one of your laboratories.");
        }
        else if (!scope.IsAdmin)
        {
            return ServiceResult.Fail("LaboratoryId", "Choose one of your laboratories.");
        }

        var date = form.Date;
        var exists = date is DateOnly d && await _db.ClosedDays.AnyAsync(c => c.Date == d && c.LaboratoryId == form.LaboratoryId, ct);
        var errors = LabCalendarRules.Validate(date, form.Reason, Today, exists);
        if (errors.Count > 0) return ServiceResult.Fail(errors[0].Field, errors[0].Message);

        var reason = Accounts.AccountRules.Tidy(form.Reason)!;
        _db.ClosedDays.Add(new ClosedDay
        {
            LaboratoryId = form.LaboratoryId,
            Date = date!.Value,
            Reason = reason,
            CreatedAt = _clock.GetUtcNow().UtcDateTime
        });
        await _db.SaveChangesAsync(ct);

        var when = date.Value.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture);
        await _alerts.NotifyAsync(NotificationType.LaboratoryChange, labName is null ? "School holiday added" : "Laboratory closed day added",
            who => labName is null
                ? $"{who} closed every laboratory on {when}: {reason}."
                : $"{who} closed {labName} on {when}: {reason}.",
            "/Laboratories/ClosedDays", ct);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> RemoveAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var day = await _db.ClosedDays.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (day is null) return ServiceResult.Missing();
        if (day.LaboratoryId is null && !scope.IsAdmin) return ServiceResult.Missing();
        if (day.LaboratoryId is int labId && !await LabsFor(scope).AnyAsync(l => l.Id == labId, ct)) return ServiceResult.Missing();
        if (day.Date < Today) return ServiceResult.Fail("", "Past closed days stay in the record.");

        _db.ClosedDays.Remove(day);
        await _db.SaveChangesAsync(ct);
        return ServiceResult.Ok();
    }
}
