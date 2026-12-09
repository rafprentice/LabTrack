using LabTrack.Models;
using LabTrack.Services.Borrowing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Data;

/// <summary>
/// Loads demo accounts, laboratories, equipment, borrow requests and closed days (see DemoDataPlan).
/// Runs only in Development, only when turned on (scripts\run.ps1 -Demo, or scripts\reset-demo.ps1
/// for a fresh database with only the demo data). Each part loads once:
///   1. Borrowing: skipped if the Physics Society demo account already exists.
///   2. Users: student details, and accounts that wait for approval, were rejected or deactivated;
///      skipped if the Chess Club demo account already exists. So running -Demo again after the
///      Users update adds only this part.
///
/// Demo accounts (password Demo@12345):
///   Organizations: physics.society@labtrack.local, robotics.club@labtrack.local
///   Students:      juan.delacruz@labtrack.local (26857575) and 5 more, see DemoDataPlan.Students
///   Waiting for approval: chess.club@labtrack.local, astronomy.society@labtrack.local
/// </summary>
public static class DemoDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var db = services.GetRequiredService<ApplicationDbContext>();
        var config = services.GetRequiredService<IConfiguration>();
        var clock = services.GetRequiredService<TimeProvider>();
        var options = services.GetRequiredService<IOptions<BorrowingOptions>>().Value;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("LabTrack.DemoData");

        if (await users.FindByEmailAsync(DemoDataPlan.PhysicsSociety.Email) is not null)
            logger.LogInformation("Borrowing demo data is already loaded.");
        else
            await SeedBorrowingAsync(users, db, config, clock, options, logger);

        await SeedUsersAsync(users, clock, logger);
        await SeedAdminAlertsAsync(db, clock, logger);
    }

    private static async Task SeedBorrowingAsync(UserManager<ApplicationUser> users, ApplicationDbContext db, IConfiguration config,
                                                 TimeProvider clock, BorrowingOptions options, ILogger logger)
    {
        var admin = await users.FindByEmailAsync(DbSeeder.AdminEmailFrom(config))
                    ?? throw new InvalidOperationException("The admin account must exist before loading demo data.");

        var physics = await CreateAsync(users, DemoDataPlan.PhysicsSociety, DbSeeder.OrganizationRole);
        var robotics = await CreateAsync(users, DemoDataPlan.RoboticsClub, DbSeeder.OrganizationRole);
        var studentIds = new List<string>();
        foreach (var student in DemoDataPlan.Students)
            studentIds.Add((await CreateAsync(users, student, DbSeeder.StudentRole)).Id);

        // Don't clash with lab codes you already created yourself
        var takenCodes = (await db.Laboratories.Select(l => l.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string UniqueCode(string code)
        {
            var candidate = code;
            for (var n = 2; takenCodes.Contains(candidate); n++) candidate = $"{code}-{n}";
            takenCodes.Add(candidate);
            return candidate;
        }

        var bundle = DemoDataPlan.Build(
            clock.GetUtcNow().UtcDateTime,
            options.ReturnTimeOfDay,
            new DemoDataPlan.People(admin.Id, physics.Id, robotics.Id, studentIds),
            UniqueCode);

        db.Laboratories.AddRange(bundle.Labs);
        db.Equipment.AddRange(bundle.Equipment);
        await db.SaveChangesAsync();

        db.BorrowRequests.AddRange(bundle.Requests);
        await db.SaveChangesAsync(); // the requests get their numbers (BR-00012) for the notification texts

        DemoDataPlan.FillReferences(bundle.Notifications);
        db.Notifications.AddRange(bundle.Notifications);
        db.ReturnRecords.AddRange(bundle.ReturnRecords);
        db.ProblemReports.AddRange(bundle.ProblemReports);
        db.ClosedDays.AddRange(bundle.ClosedDays);
        await db.SaveChangesAsync();

        logger.LogInformation("Demo data loaded: {Labs} labs, {Items} equipment items, {Requests} borrow requests, {Closed} closed days.",
            bundle.Labs.Count, bundle.Equipment.Count, bundle.Requests.Count, bundle.ClosedDays.Count);
    }

    /// <summary>Users module demo: fills in the demo accounts' details and adds the extra accounts. Once.</summary>
    public static async Task SeedUsersAsync(UserManager<ApplicationUser> users, TimeProvider clock, ILogger logger)
    {
        if (await users.FindByEmailAsync(DemoDataPlan.UsersMarkerEmail) is not null)
        {
            logger.LogInformation("Users demo data is already loaded.");
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        DateTime DaysAgo(int days) => nowUtc.AddDays(-days).AddMinutes(-37 * days); // spread the times a little

        // 1. Details for the demo students and organizations (only fields that are still empty)
        foreach (var p in DemoDataPlan.StudentProfiles)
        {
            var user = await users.FindByEmailAsync(p.Email);
            if (user is null) continue;
            ApplyProfile(user, p);
            user.RegisteredAt ??= DaysAgo(p.RegisteredDaysAgo);
            await users.UpdateAsync(user);
        }
        foreach (var (email, phone, days) in DemoDataPlan.OrganizationProfiles)
        {
            var user = await users.FindByEmailAsync(email);
            if (user is null) continue;
            user.PhoneNumber ??= phone;
            user.RegisteredAt ??= DaysAgo(days);
            await users.UpdateAsync(user);
        }

        // 2. Accounts for every Users case (the marker account is created last)
        foreach (var extra in DemoDataPlan.ExtraAccounts.OrderBy(e => e.Account.Email == DemoDataPlan.UsersMarkerEmail))
        {
            if (await users.FindByEmailAsync(extra.Account.Email) is not null) continue;
            var role = extra.Account.CharterCode is null ? DbSeeder.StudentRole : DbSeeder.OrganizationRole;
            var user = await CreateAsync(users, extra.Account, role, u =>
            {
                u.Status = extra.State;
                u.StatusNote = extra.Note;
                u.StatusChangedAt = extra.State is AccountState.Rejected or AccountState.Deactivated ? DaysAgo(Math.Max(0, extra.RegisteredDaysAgo - 2)) : null;
                u.RegisteredAt = DaysAgo(extra.RegisteredDaysAgo);
                u.PhoneNumber = extra.Phone;
                if (extra.Profile is not null) ApplyProfile(u, extra.Profile);
            });
            logger.LogInformation("Demo account {Email} ({State}) added.", user.Email, extra.State);
        }
    }

    /// <summary>
    /// Notifications demo: fills the Admin's bell from what is already in the database (organizations waiting
    /// for approval, students who signed up in the last 2 weeks, reminders the laboratories sent). Once.
    /// </summary>
    public static async Task SeedAdminAlertsAsync(ApplicationDbContext db, TimeProvider clock, ILogger logger)
    {
        var roles = await db.Roles.Select(r => new { r.Id, r.Name }).ToListAsync();
        string? RoleId(string name) => roles.FirstOrDefault(r => r.Name == name)?.Id;
        var adminRole = RoleId(DbSeeder.AdminRole);
        var orgRole = RoleId(DbSeeder.OrganizationRole) ?? "-";
        var studentRole = RoleId(DbSeeder.StudentRole) ?? "-";
        if (adminRole is null) return;

        var admins = await db.UserRoles.Where(ur => ur.RoleId == adminRole).Select(ur => ur.UserId).ToListAsync();
        if (admins.Count == 0) return;
        var hasAlerts = await db.Notifications.AnyAsync(n => admins.Contains(n.UserId)
            && (n.Type == NotificationType.NewAccount || n.Type == NotificationType.AccountChange || n.Type == NotificationType.EquipmentChange
                || n.Type == NotificationType.LaboratoryChange || n.Type == NotificationType.ReminderSent));
        if (hasAlerts)
        {
            logger.LogInformation("Notifications demo data is already loaded.");
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var alerts = new List<(DateTime At, NotificationType Type, string Title, string Message, string Link, string? SenderId)>();

        var people = await db.Users
            .Where(u => u.RegisteredAt != null)
            .Select(u => new
            {
                u.Id, u.DisplayName, u.CharterCode, u.StudentId, u.Course, u.Status, At = u.RegisteredAt!.Value,
                IsOrg = db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == orgRole),
                IsStudent = db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == studentRole)
            })
            .ToListAsync();
        foreach (var p in people.Where(p => p.IsOrg && p.Status == AccountState.Pending))
            alerts.Add((p.At, NotificationType.NewAccount, "Organization waiting for approval",
                $"{p.DisplayName} (charter {p.CharterCode}) signed up as an organization. Approve or reject it in Users.", $"/Users/Details/{p.Id}", null));
        foreach (var p in people.Where(p => p.IsStudent && p.At >= nowUtc.AddDays(-14)))
            alerts.Add((p.At, NotificationType.NewAccount, "New student account",
                $"{p.DisplayName} (ID {p.StudentId}, {p.Course}) signed up as a student.", $"/Users/Details/{p.Id}", null));

        var reminders = await db.Notifications
            .Where(n => n.Type == NotificationType.OverdueFollowUp && n.SenderId != null && n.BorrowRequestId != null
                     && n.UserId == n.BorrowRequest!.BorrowerId
                     && db.UserRoles.Any(ur => ur.UserId == n.SenderId && ur.RoleId == orgRole))
            .Select(n => new
            {
                n.CreatedAt, n.SenderId, RequestId = n.BorrowRequestId!.Value,
                Sender = n.Sender!.DisplayName, Borrower = n.User!.DisplayName, Lab = n.BorrowRequest!.Laboratory!.Name
            })
            .ToListAsync();
        foreach (var r in reminders)
            alerts.Add((r.CreatedAt, NotificationType.ReminderSent, $"Reminder sent for {BorrowRequest.FormatReference(r.RequestId)}",
                $"{r.Sender} reminded {r.Borrower} to return the items borrowed from {r.Lab}.", $"/BorrowRequests/Details/{r.RequestId}", r.SenderId));

        foreach (var adminId in admins)
            foreach (var a in alerts)
                db.Notifications.Add(new Notification
                {
                    UserId = adminId,
                    Type = a.Type,
                    Title = a.Title,
                    Message = a.Message,
                    Link = a.Link,
                    SenderId = a.SenderId,
                    CreatedAt = a.At,
                    ReadAt = a.At < nowUtc.AddDays(-2) ? a.At.AddHours(1) : null // older ones already read
                });
        await db.SaveChangesAsync();
        logger.LogInformation("Notifications demo data loaded: {Count} alerts for the Admin.", alerts.Count);
    }

    private static void ApplyProfile(ApplicationUser user, DemoDataPlan.StudentProfile p)
    {
        user.FirstName ??= p.FirstName;
        user.LastName ??= p.LastName;
        user.Course ??= p.Course;
        user.YearLevel ??= p.YearLevel;
        user.BirthDate ??= p.BirthDate;
        user.PhoneNumber ??= p.Phone;
        user.Address ??= p.Address;
    }

    private static async Task<ApplicationUser> CreateAsync(UserManager<ApplicationUser> users, DemoDataPlan.DemoAccount account, string role,
                                                         Action<ApplicationUser>? setUp = null)
    {
        var user = new ApplicationUser
        {
            UserName = account.Email,
            Email = account.Email,
            EmailConfirmed = true,
            DisplayName = account.Name,
            StudentId = account.StudentId,
            CharterCode = account.CharterCode
        };
        setUp?.Invoke(user);

        var created = await users.CreateAsync(user, DemoDataPlan.Password);
        if (!created.Succeeded)
            throw new InvalidOperationException($"Could not create demo account {account.Email}: " +
                string.Join("; ", created.Errors.Select(e => e.Description)));

        var added = await users.AddToRoleAsync(user, role);
        if (!added.Succeeded)
            throw new InvalidOperationException($"Could not add {account.Email} to {role}: " +
                string.Join("; ", added.Errors.Select(e => e.Description)));

        return user;
    }
}
