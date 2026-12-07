using LabTrack.Models;
using Microsoft.AspNetCore.Identity;

namespace LabTrack.Data;

/// <summary>
/// Creates the three LabTrack roles and a default Admin account on startup.
/// Safe to run every time: it only adds what is missing.
///
/// Default admin (Development only, change it with User Secrets):
///   Email:    admin@labtrack.local
///   Password: Admin@12345
///
/// To use your own values without committing them:
///   dotnet user-secrets set "SeedAdmin:Email" "you@example.com"
///   dotnet user-secrets set "SeedAdmin:Password" "YourStrongP@ss1"
/// </summary>
public static class DbSeeder
{
    public const string AdminRole = "Admin";
    public const string OrganizationRole = "Organization";
    public const string StudentRole = "Student";

    public static readonly string[] Roles = [AdminRole, OrganizationRole, StudentRole];

    private const string DefaultAdminEmail = "admin@labtrack.local";
    private const string DevelopmentAdminPassword = "Admin@12345";
    private const string DefaultAdminName = "System Administrator";

    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var config = services.GetRequiredService<IConfiguration>();
        var env = services.GetRequiredService<IHostEnvironment>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("LabTrack.DbSeeder");

        await SeedRolesAsync(roleManager);
        await SeedAdminAsync(userManager, config, env, logger);
    }

    public static async Task SeedRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in Roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                ThrowIfFailed(result, $"create role '{role}'");
            }
        }
    }

    /// <summary>The admin account's email (User Secrets "SeedAdmin:Email", or the default).</summary>
    public static string AdminEmailFrom(IConfiguration config) => config["SeedAdmin:Email"] ?? DefaultAdminEmail;

    public static async Task SeedAdminAsync(UserManager<ApplicationUser> userManager, IConfiguration config,
                                            IHostEnvironment env, ILogger logger)
    {
        var email = AdminEmailFrom(config);

        // Outside Development there is no default password: it must come from configuration.
        var password = config["SeedAdmin:Password"]
                       ?? (env.IsDevelopment() ? DevelopmentAdminPassword : null);

        var admin = await userManager.FindByEmailAsync(email);
        if (admin is null)
        {
            if (password is null)
            {
                logger.LogWarning("No admin account was created. Set SeedAdmin:Password in configuration.");
                return;
            }

            admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                DisplayName = DefaultAdminName,
                EmailConfirmed = true, // so the admin can log in without an email link
                RegisteredAt = DateTime.UtcNow
            };

            var created = await userManager.CreateAsync(admin, password);
            ThrowIfFailed(created, $"create the admin account '{email}'");
            logger.LogInformation("Created default admin account {Email}.", email);
        }

        // Accounts created before DisplayName existed get a readable name.
        if (string.IsNullOrWhiteSpace(admin.DisplayName))
        {
            admin.DisplayName = DefaultAdminName;
            ThrowIfFailed(await userManager.UpdateAsync(admin), $"set the admin's display name");
        }

        // The default admin must always be able to log in.
        if (admin.Status != AccountState.Active)
        {
            admin.Status = AccountState.Active;
            ThrowIfFailed(await userManager.UpdateAsync(admin), "reactivate the admin account");
        }

        if (!await userManager.IsInRoleAsync(admin, AdminRole))
        {
            var added = await userManager.AddToRoleAsync(admin, AdminRole);
            ThrowIfFailed(added, $"add '{email}' to the {AdminRole} role");
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string action)
    {
        if (result.Succeeded) return;
        var errors = string.Join("; ", result.Errors.Select(e => e.Description));
        throw new InvalidOperationException($"Could not {action}: {errors}");
    }
}
