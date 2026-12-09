using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Notifications;
using LabTrack.Validation;
using LabTrack.ViewModels.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Accounts;

public sealed record SettingsResult(bool Succeeded, string? Message, IReadOnlyList<FieldError> Errors)
{
    public static SettingsResult Done(string message) => new(true, message, []);
    public static SettingsResult Fail(params FieldError[] errors) => new(false, null, errors);
}

/// <summary>
/// Settings for the logged-in Admin, Organization or Student: their own account details and password.
/// The Admin's email is fixed (configuration "SeedAdmin:Email"): if it changed, LabTrack would
/// create the default Admin account again the next time it starts.
/// A student's name, Student ID and birthday are changed by the Admin (Users > Edit).
/// </summary>
public interface IAccountSettingsService
{
    Task<SettingsViewModel?> GetAsync(string userId, CancellationToken ct = default);
    Task<SettingsResult> UpdateDetailsAsync(string userId, AccountDetailsForm form, CancellationToken ct = default);
    Task<SettingsResult> ChangePasswordAsync(string userId, ChangePasswordForm form, CancellationToken ct = default);

    /// <summary>
    /// First log-in with a temporary password (Admin-made account or a password reset): choose your own,
    /// and agree to the privacy notice if not done yet.
    /// </summary>
    Task<SettingsResult> FinishFirstLoginAsync(string userId, FirstLoginForm form, CancellationToken ct = default);

    /// <summary>Name to greet on the first log-in page, and whether the privacy notice still needs agreeing to.</summary>
    Task<(string Name, bool NeedsPrivacy, bool MustChange)?> FirstLoginInfoAsync(string userId, CancellationToken ct = default);
}

public class AccountSettingsService : IAccountSettingsService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAdminAlerts _alerts;
    private readonly BorrowingOptions _borrowing;
    private readonly TimeProvider _clock;

    public AccountSettingsService(ApplicationDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
                                  IAdminAlerts alerts, IOptions<BorrowingOptions> borrowing, TimeProvider clock)
    {
        _clock = clock;
        _db = db;
        _users = users;
        _signIn = signIn;
        _alerts = alerts;
        _borrowing = borrowing.Value;
    }

    private async Task<SettingsRole> RoleOfAsync(ApplicationUser user) =>
        await _users.IsInRoleAsync(user, DbSeeder.AdminRole) ? SettingsRole.Admin
        : await _users.IsInRoleAsync(user, DbSeeder.StudentRole) ? SettingsRole.Student
        : SettingsRole.Organization;

    public async Task<SettingsViewModel?> GetAsync(string userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return null;
        var role = await RoleOfAsync(user);
        var isAdmin = role == SettingsRole.Admin;

        var returnTime = _borrowing.ReturnTimeOfDay;
        var adminRoleId = await _db.Roles.Where(r => r.Name == DbSeeder.AdminRole).Select(r => r.Id).FirstOrDefaultAsync(ct);

        return new SettingsViewModel
        {
            Role = role,
            RoleLabel = role switch { SettingsRole.Admin => "Administrator", SettingsRole.Student => "Student", _ => "Organization" },
            Email = user.Email ?? "",
            CharterCode = user.CharterCode,
            RegisteredAtLocal = user.RegisteredAt is DateTime reg ? LocalTime.FromUtc(reg) : null,
            StudentId = user.StudentId,
            BirthDate = user.BirthDate,
            Age = user.BirthDate is DateOnly born ? AccountRules.Age(born, DateOnly.FromDateTime(LocalTime.Now(_clock))) : null,
            Laboratories = role != SettingsRole.Organization
                ? []
                : await _db.Laboratories.Where(l => l.OrganizationId == userId).OrderBy(l => l.Name).Select(l => l.Name + " (" + l.Code + ")").ToListAsync(ct),
            ReturnTimeLabel = BorrowRules.FormatTime(returnTime),
            ReminderTimeLabel = BorrowRules.FormatTime(returnTime.AddMinutes(-_borrowing.ReminderMinutesBefore)),
            OtherAdmins = adminRoleId is null ? 0 : await _db.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId && ur.UserId != userId, ct),
            Details = new AccountDetailsForm
            {
                Name = user.DisplayName,
                Email = user.Email,
                PhoneNumber = PhoneNumberFormat.Display(user.PhoneNumber),
                Course = user.Course,
                YearLevel = user.YearLevel,
                Address = user.Address
            }
        };
    }

    public async Task<SettingsResult> UpdateDetailsAsync(string userId, AccountDetailsForm form, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return SettingsResult.Fail(new FieldError("", "Your account was not found. Log in again."));
        var role = await RoleOfAsync(user);
        var isAdmin = role == SettingsRole.Admin;
        var isStudent = role == SettingsRole.Student;

        var name = isStudent ? user.DisplayName : AccountRules.Tidy(form.Name); // a student's name is changed by the Admin
        var email = isAdmin ? user.Email : form.Email?.Trim();
        var phone = PhoneNumberFormat.Normalize(form.PhoneNumber);
        var course = isStudent ? AccountRules.Tidy(form.Course) : user.Course;
        var yearLevel = isStudent ? form.YearLevel : user.YearLevel;
        var address = isStudent ? AccountRules.Tidy(form.Address) : user.Address;
        var emailChanged = !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase);

        var errors = SettingsRules.ValidateDetails(role, name, email, form.PhoneNumber, emailChanged, form.CurrentPassword,
            course, yearLevel, address).ToList();
        if (errors.Count == 0 && role == SettingsRole.Organization)
        {
            var upper = name!.ToUpperInvariant();
            if (await _db.Users.AnyAsync(u => u.Id != userId && u.CharterCode != null && u.DisplayName.ToUpper() == upper, ct))
                errors.Add(new(nameof(form.Name), "An organization with this name already has an account."));
        }
        if (errors.Count == 0 && emailChanged)
        {
            if (await _users.FindByEmailAsync(email!) is { } other && other.Id != userId)
                errors.Add(new(nameof(form.Email), "Another account already uses this email."));
            else if (!await _users.CheckPasswordAsync(user, form.CurrentPassword!))
                errors.Add(new(nameof(form.CurrentPassword), "That is not your current password."));
        }
        if (errors.Count > 0) return SettingsResult.Fail(errors.ToArray());

        var changes = AlertText.Changes(
            ("name", user.DisplayName, name),
            ("course", user.Course, course),
            ("year level", AccountRules.YearLevelLabel(user.YearLevel), AccountRules.YearLevelLabel(yearLevel)),
            ("address", user.Address, address),
            ("email", user.Email, email),
            ("contact number", PhoneNumberFormat.Display(user.PhoneNumber), PhoneNumberFormat.Display(phone)));
        if (changes.Length == 0) return SettingsResult.Done("Nothing changed.");

        user.DisplayName = name!;
        user.PhoneNumber = phone;
        user.Course = course;
        user.YearLevel = yearLevel;
        user.Address = address;
        if (emailChanged)
        {
            // The email is also the login name.
            user.Email = email;
            user.UserName = email;
            user.EmailConfirmed = true;
        }

        var saved = await _users.UpdateAsync(user); // also normalizes the email and user name
        if (!saved.Succeeded)
            return SettingsResult.Fail(saved.Errors.Select(e => new FieldError(
                e.Code is "DuplicateUserName" or "DuplicateEmail" or "InvalidEmail" or "InvalidUserName" ? nameof(form.Email) : "", e.Description)).ToArray());

        if (emailChanged)
        {
            await _users.UpdateSecurityStampAsync(user); // other devices logged in with the old email are signed out
            await _signIn.RefreshSignInAsync(user);       // this one stays logged in
        }

        await _alerts.NotifyAsync(NotificationType.AccountChange, "Account details changed",
            who => $"{who} changed {(role == SettingsRole.Organization ? "its" : "their")} account details: {changes}.", $"/Users/Details/{user.Id}", ct);

        return SettingsResult.Done(emailChanged ? "Saved. Use your new email the next time you log in." : "Your account details were saved.");
    }

    public async Task<SettingsResult> ChangePasswordAsync(string userId, ChangePasswordForm form, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return SettingsResult.Fail(new FieldError("", "Your account was not found. Log in again."));

        if (form.NewPassword == form.CurrentPassword)
            return SettingsResult.Fail(new FieldError(nameof(form.NewPassword), "Choose a password different from your current one."));

        var result = await _users.ChangePasswordAsync(user, form.CurrentPassword, form.NewPassword);
        if (!result.Succeeded)
            return SettingsResult.Fail(result.Errors.Select(e => new FieldError(
                e.Code == "PasswordMismatch" ? nameof(form.CurrentPassword) : nameof(form.NewPassword),
                e.Code == "PasswordMismatch" ? "That is not your current password." : e.Description)).ToArray());

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _users.UpdateAsync(user);
        }
        await _signIn.RefreshSignInAsync(user); // other devices are signed out; this one stays logged in
        return SettingsResult.Done("Your password was changed. Other devices were logged out.");
    }

    public async Task<(string Name, bool NeedsPrivacy, bool MustChange)?> FirstLoginInfoAsync(string userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        return user is null ? null : (UserDirectory.NameOf(user), user.PrivacyConsentAt is null, user.MustChangePassword);
    }

    public async Task<SettingsResult> FinishFirstLoginAsync(string userId, FirstLoginForm form, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return SettingsResult.Fail(new FieldError("", "Your account was not found. Log in again."));
        if (user.PrivacyConsentAt is null && !form.AgreeToPrivacy)
            return SettingsResult.Fail(new FieldError(nameof(form.AgreeToPrivacy), AccountRules.PrivacyConsentRequired));
        if (form.NewPassword == form.CurrentPassword)
            return SettingsResult.Fail(new FieldError(nameof(form.NewPassword), "Choose a password different from the temporary one."));

        var result = await _users.ChangePasswordAsync(user, form.CurrentPassword, form.NewPassword);
        if (!result.Succeeded)
            return SettingsResult.Fail(result.Errors.Select(e => new FieldError(
                e.Code == "PasswordMismatch" ? nameof(form.CurrentPassword) : nameof(form.NewPassword),
                e.Code == "PasswordMismatch" ? "That is not the temporary password the Admin gave you." : e.Description)).ToArray());

        user.MustChangePassword = false;
        user.PrivacyConsentAt ??= _clock.GetUtcNow().UtcDateTime;
        await _users.UpdateAsync(user);
        await _signIn.RefreshSignInAsync(user);
        return SettingsResult.Done("Your password is set. Welcome to LabTrack!");
    }
}

/// <summary>Checks for Settings > Account details (no database code, unit tested).</summary>
public static class SettingsRules
{
    public static IEnumerable<FieldError> ValidateDetails(SettingsRole role, string? name, string? email, string? phoneTyped,
                                                          bool emailChanged, string? currentPassword,
                                                          string? course = null, int? yearLevel = null, string? address = null)
    {
        if (role != SettingsRole.Student) // a student's name is shown, not edited
        {
            if (string.IsNullOrWhiteSpace(name))
                yield return new(nameof(AccountDetailsForm.Name), "Enter a name.");
            else if (name.Length > 150)
                yield return new(nameof(AccountDetailsForm.Name), "Use at most 150 characters.");
        }

        if (role == SettingsRole.Student)
        {
            if (string.IsNullOrWhiteSpace(course))
                yield return new(nameof(AccountDetailsForm.Course), "Enter your course or program.");
            else if (course.Length > 100)
                yield return new(nameof(AccountDetailsForm.Course), "Use 100 characters or fewer.");

            if (yearLevel is not int year || year < AccountRules.MinYearLevel || year > AccountRules.MaxYearLevel)
                yield return new(nameof(AccountDetailsForm.YearLevel), "Choose 1st to 5th year.");

            if (string.IsNullOrWhiteSpace(address))
                yield return new(nameof(AccountDetailsForm.Address), "Enter your address.");
            else if (address.Length > 200)
                yield return new(nameof(AccountDetailsForm.Address), "Use 200 characters or fewer.");

            if (string.IsNullOrWhiteSpace(phoneTyped))
                yield return new(nameof(AccountDetailsForm.PhoneNumber), "Enter your contact number.");
        }

        if (role != SettingsRole.Admin)
        {
            if (string.IsNullOrWhiteSpace(email))
                yield return new(nameof(AccountDetailsForm.Email), "Enter your email.");
            else if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) || email.Length > 256)
                yield return new(nameof(AccountDetailsForm.Email), "Enter a valid email address.");
            else if (emailChanged && string.IsNullOrEmpty(currentPassword))
                yield return new(nameof(AccountDetailsForm.CurrentPassword), "Enter your current password to change your email.");
        }

        if (!string.IsNullOrWhiteSpace(phoneTyped) && !PhoneNumberFormat.IsValid(phoneTyped))
            yield return new(nameof(AccountDetailsForm.PhoneNumber), PhoneNumberFormat.ErrorMessage);
    }
}
