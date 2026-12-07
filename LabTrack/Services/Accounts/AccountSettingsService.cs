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
/// Settings for the logged-in Admin or Organization: their own account details and password.
/// The Admin's email is fixed (configuration "SeedAdmin:Email"): if it changed, LabTrack would
/// create the default Admin account again the next time it starts.
/// </summary>
public interface IAccountSettingsService
{
    Task<SettingsViewModel?> GetAsync(string userId, CancellationToken ct = default);
    Task<SettingsResult> UpdateDetailsAsync(string userId, AccountDetailsForm form, CancellationToken ct = default);
    Task<SettingsResult> ChangePasswordAsync(string userId, ChangePasswordForm form, CancellationToken ct = default);
}

public class AccountSettingsService : IAccountSettingsService
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAdminAlerts _alerts;
    private readonly BorrowingOptions _borrowing;

    public AccountSettingsService(ApplicationDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
                                  IAdminAlerts alerts, IOptions<BorrowingOptions> borrowing)
    {
        _db = db;
        _users = users;
        _signIn = signIn;
        _alerts = alerts;
        _borrowing = borrowing.Value;
    }

    public async Task<SettingsViewModel?> GetAsync(string userId, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return null;
        var isAdmin = await _users.IsInRoleAsync(user, DbSeeder.AdminRole);

        var returnTime = _borrowing.ReturnTimeOfDay;
        var adminRoleId = await _db.Roles.Where(r => r.Name == DbSeeder.AdminRole).Select(r => r.Id).FirstOrDefaultAsync(ct);

        return new SettingsViewModel
        {
            IsAdmin = isAdmin,
            RoleLabel = isAdmin ? "Administrator" : "Organization",
            Email = user.Email ?? "",
            CharterCode = user.CharterCode,
            RegisteredAtLocal = user.RegisteredAt is DateTime reg ? LocalTime.FromUtc(reg) : null,
            Laboratories = isAdmin
                ? []
                : await _db.Laboratories.Where(l => l.OrganizationId == userId).OrderBy(l => l.Name).Select(l => l.Name + " (" + l.Code + ")").ToListAsync(ct),
            ReturnTimeLabel = BorrowRules.FormatTime(returnTime),
            ReminderTimeLabel = BorrowRules.FormatTime(returnTime.AddMinutes(-_borrowing.ReminderMinutesBefore)),
            OtherAdmins = adminRoleId is null ? 0 : await _db.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId && ur.UserId != userId, ct),
            Details = new AccountDetailsForm
            {
                Name = user.DisplayName,
                Email = user.Email,
                PhoneNumber = PhoneNumberFormat.Display(user.PhoneNumber)
            }
        };
    }

    public async Task<SettingsResult> UpdateDetailsAsync(string userId, AccountDetailsForm form, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(userId);
        if (user is null) return SettingsResult.Fail(new FieldError("", "Your account was not found. Log in again."));
        var isAdmin = await _users.IsInRoleAsync(user, DbSeeder.AdminRole);
        var isOrganization = !isAdmin && await _users.IsInRoleAsync(user, DbSeeder.OrganizationRole);

        var name = AccountRules.Tidy(form.Name);
        var email = isAdmin ? user.Email : form.Email?.Trim();
        var phone = PhoneNumberFormat.Normalize(form.PhoneNumber);
        var emailChanged = !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase);

        var errors = SettingsRules.ValidateDetails(name, email, form.PhoneNumber, isAdmin, emailChanged, form.CurrentPassword).ToList();
        if (errors.Count == 0 && isOrganization)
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
            ("email", user.Email, email),
            ("contact number", PhoneNumberFormat.Display(user.PhoneNumber), PhoneNumberFormat.Display(phone)));
        if (changes.Length == 0) return SettingsResult.Done("Nothing changed.");

        user.DisplayName = name!;
        user.PhoneNumber = phone;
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
            who => $"{who} changed {(isAdmin ? "their" : "its")} account details: {changes}.", $"/Users/Details/{user.Id}", ct);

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

        await _signIn.RefreshSignInAsync(user); // other devices are signed out; this one stays logged in
        return SettingsResult.Done("Your password was changed. Other devices were logged out.");
    }
}

/// <summary>Checks for Settings > Account details (no database code, unit tested).</summary>
public static class SettingsRules
{
    public static IEnumerable<FieldError> ValidateDetails(string? name, string? email, string? phoneTyped, bool isAdmin,
                                                          bool emailChanged, string? currentPassword)
    {
        if (string.IsNullOrWhiteSpace(name))
            yield return new(nameof(AccountDetailsForm.Name), "Enter a name.");
        else if (name.Length > 150)
            yield return new(nameof(AccountDetailsForm.Name), "Use at most 150 characters.");

        if (!isAdmin)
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
