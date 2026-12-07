using LabTrack.Models;
using LabTrack.Services.Borrowing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Data;

/// <summary>
/// Loads demo accounts, laboratories, equipment and borrow requests.
/// Runs only in Development, only when turned on (scripts\run.ps1 -Demo). Each part loads once:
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
        db.Notifications.AddRange(bundle.Notifications);
        await db.SaveChangesAsync();

        logger.LogInformation("Demo data loaded: {Labs} labs, {Items} equipment items, {Requests} borrow requests.",
            bundle.Labs.Count, bundle.Equipment.Count, bundle.Requests.Count);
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
