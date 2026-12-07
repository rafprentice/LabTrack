using LabTrack.Models;
using LabTrack.Services.Borrowing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Data;

/// <summary>
/// Loads demo accounts, laboratories, equipment and borrow requests.
/// Runs only in Development, only when turned on (scripts\run.ps1 -Demo), and only once:
/// if the demo organization account already exists, it does nothing.
///
/// Demo accounts (password Demo@12345):
///   Organizations: physics.society@labtrack.local, robotics.club@labtrack.local
///   Students:      juan.delacruz@labtrack.local (26857575) and 5 more, see DemoDataPlan.Students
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
        {
            logger.LogInformation("Demo data is already loaded.");
            return;
        }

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

    private static async Task<ApplicationUser> CreateAsync(UserManager<ApplicationUser> users, DemoDataPlan.DemoAccount account, string role)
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
