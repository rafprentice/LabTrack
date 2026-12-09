using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Accounts;

public sealed record RegistrationResult(ApplicationUser? User, IReadOnlyList<FieldError> Errors)
{
    public bool Succeeded => User is not null;
}

/// <summary>Creates Student and Organization accounts from the Register page.</summary>
public interface IAccountRegistration
{
    Task<RegistrationResult> RegisterAsync(RegisterInput input, CancellationToken ct = default);
}

public class AccountRegistration : IAccountRegistration
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly IAdminAlerts _alerts;

    public AccountRegistration(UserManager<ApplicationUser> users, ApplicationDbContext db, TimeProvider clock, IAdminAlerts alerts)
    {
        _users = users;
        _db = db;
        _clock = clock;
        _alerts = alerts;
    }

    public async Task<RegistrationResult> RegisterAsync(RegisterInput input, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(LocalTime.FromUtc(nowUtc));

        var errors = AccountRules.ValidateProfile(input, today).ToList();
        if (!input.AgreeToRules)
            errors.Add(new(nameof(input.AgreeToRules), "Please agree to the borrowing rules."));
        if (!input.AgreeToPrivacy)
            errors.Add(new(nameof(input.AgreeToPrivacy), AccountRules.PrivacyConsentRequired));
        errors.AddRange(await AccountUniqueness.CheckAsync(_db, input, exceptUserId: null, ct));
        if (!string.IsNullOrWhiteSpace(input.Email) && await _users.FindByEmailAsync(input.Email.Trim()) is not null)
            errors.Add(new(nameof(input.Email), "An account with this email already exists."));
        if (errors.Count > 0)
            return new(null, errors);

        var email = input.Email.Trim();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true, // offline app: no confirmation email
            RegisteredAt = nowUtc,
            PrivacyConsentAt = nowUtc,
            Status = AccountRules.StateAfterSignUp(input.Kind)
        };
        AccountRules.ApplyProfile(input, user);

        var created = await _users.CreateAsync(user, input.Password);
        if (!created.Succeeded)
            return new(null, created.Errors.Select(ToFieldError).ToList());

        var role = input.Kind == AccountKind.Organization ? DbSeeder.OrganizationRole : DbSeeder.StudentRole;
        var added = await _users.AddToRoleAsync(user, role);
        if (!added.Succeeded)
        {
            await _users.DeleteAsync(user); // don't leave an account without a role
            return new(null, [new("", "Your account could not be created. Please try again.")]);
        }

        if (input.Kind == AccountKind.Organization)
            await _alerts.NotifyAsync(NotificationType.NewAccount, "Organization waiting for approval",
                _ => $"{user.DisplayName} (charter {user.CharterCode}) signed up as an organization. Approve or reject it in Users.",
                $"/Users/Details/{user.Id}", ct);
        else
            await _alerts.NotifyAsync(NotificationType.NewAccount, "New student account",
                _ => $"{user.DisplayName} (ID {user.StudentId}, {user.Course}) signed up as a student.",
                $"/Users/Details/{user.Id}", ct);

        return new(user, []);
    }

    /// <summary>Identity's messages, put next to the right field.</summary>
    private static FieldError ToFieldError(IdentityError e) => e.Code switch
    {
        "DuplicateUserName" or "DuplicateEmail" => new(nameof(RegisterInput.Email), "An account with this email already exists."),
        "InvalidEmail" or "InvalidUserName" => new(nameof(RegisterInput.Email), "Enter a valid email address."),
        _ when e.Code.StartsWith("Password", StringComparison.Ordinal) => new(nameof(RegisterInput.Password), e.Description),
        _ => new("", e.Description)
    };
}

/// <summary>Student IDs, charter codes and organization names must not be used by another account.</summary>
public static class AccountUniqueness
{
    public static async Task<IReadOnlyList<FieldError>> CheckAsync(ApplicationDbContext db, ProfileInput p, string? exceptUserId, CancellationToken ct)
    {
        var errors = new List<FieldError>();
        var others = db.Users.Where(u => exceptUserId == null || u.Id != exceptUserId);

        if (p.Kind == AccountKind.Student)
        {
            var studentId = p.StudentId?.Trim();
            if (!string.IsNullOrEmpty(studentId) && await others.AnyAsync(u => u.StudentId == studentId, ct))
                errors.Add(new(nameof(p.StudentId), "Another account already uses this Student ID."));
        }
        else
        {
            var code = AccountRules.NormalizeCharterCode(p.CharterCode);
            if (code is not null && await others.AnyAsync(u => u.CharterCode == code, ct))
                errors.Add(new(nameof(p.CharterCode), "Another organization already uses this charter code."));

            var name = AccountRules.Tidy(p.OrganizationName)?.ToUpperInvariant();
            if (name is not null && await others.AnyAsync(u => u.CharterCode != null && u.DisplayName.ToUpper() == name, ct))
                errors.Add(new(nameof(p.OrganizationName), "An organization with this name already has an account."));
        }
        return errors;
    }
}
