using System.Globalization;
using System.Text;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Email;
using LabTrack.Services.Notifications;
using LabTrack.Services.Admin;
using LabTrack.Services.Borrowing;
using LabTrack.Validation;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Accounts;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Accounts;

/// <summary>
/// The Admin's Users pages. People sign up themselves (Register page); the Admin approves or rejects
/// organizations, edits details, deactivates / reactivates accounts and resets passwords.
/// </summary>
public interface IUserAdminService
{
    Task<UsersIndexViewModel> GetIndexAsync(UsersQuery query, string currentUserId, CancellationToken ct = default);
    Task<byte[]> ExportCsvAsync(UsersQuery query, CancellationToken ct = default);
    Task<UserDetailsViewModel?> GetDetailsAsync(string id, string currentUserId, CancellationToken ct = default);

    Task<UserEditForm?> GetEditFormAsync(string id, CancellationToken ct = default);
    Task<UserActionResult> UpdateAsync(string id, UserEditForm form, CancellationToken ct = default);

    Task<UserActionResult> ApproveAsync(string id, CancellationToken ct = default);
    Task<StatusChangeViewModel?> GetStatusChangeAsync(string id, bool deactivate, CancellationToken ct = default);
    Task<UserActionResult> RejectAsync(string id, string? reason, CancellationToken ct = default);
    Task<UserActionResult> DeactivateAsync(string id, string? reason, string currentUserId, CancellationToken ct = default);
    Task<UserActionResult> ReactivateAsync(string id, CancellationToken ct = default);

    Task<ResetPasswordViewModel?> GetResetPasswordAsync(string id, CancellationToken ct = default);
    Task<UserActionResult> ResetPasswordAsync(string id, string newPassword, CancellationToken ct = default);

    /// <summary>
    /// Creates an active organization account with a temporary password (shown once to the Admin).
    /// The organization must choose its own password at first log-in.
    /// </summary>
    Task<(OrganizationAddedViewModel? Added, IReadOnlyList<FieldError> Errors)> AddOrganizationAsync(AddOrganizationForm form, CancellationToken ct = default);

    /// <summary>"Recent Registrations" on the Admin Dashboard: pending organizations first, then newest.</summary>
    Task<PagedResult<RegistrationRowViewModel>> RecentRegistrationsAsync(AccountTypeFilter filter, int page, CancellationToken ct = default);
}

public class UserAdminService : IUserAdminService
{
    public const int PageSize = 10;
    public const int DashboardPageSize = 5;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly TimeProvider _clock;
    private readonly IAdminAlerts _alerts;
    private readonly INotificationMailer _mail;

    public UserAdminService(ApplicationDbContext db, UserManager<ApplicationUser> users, TimeProvider clock, IAdminAlerts alerts,
        INotificationMailer mail)
    {
        _db = db;
        _mail = mail;
        _users = users;
        _clock = clock;
        _alerts = alerts;
    }

    // ---------------------------------------------------------------- roles

    private sealed record RoleIds(string? Admin, string? Organization, string? Student);

    private async Task<RoleIds> RoleIdsAsync(CancellationToken ct)
    {
        var roles = await _db.Roles.Select(r => new { r.Id, r.Name }).ToListAsync(ct);
        string? Id(string name) => roles.FirstOrDefault(r => r.Name == name)?.Id;
        return new(Id(DbSeeder.AdminRole), Id(DbSeeder.OrganizationRole), Id(DbSeeder.StudentRole));
    }

    private IQueryable<ApplicationUser> InRole(IQueryable<ApplicationUser> q, string? roleId) =>
        roleId is null ? q.Where(u => false) : q.Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));

    /// <summary>Students and organizations (the accounts the Admin manages).</summary>
    private IQueryable<ApplicationUser> Members(RoleIds r) =>
        _db.Users.Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && (ur.RoleId == r.Student || ur.RoleId == r.Organization)));

    private async Task<UserRole> RoleOfAsync(string userId, RoleIds r, CancellationToken ct)
    {
        var roleIds = await _db.UserRoles.Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToListAsync(ct);
        return roleIds.Contains(r.Admin ?? "-") ? UserRole.Admin
             : roleIds.Contains(r.Organization ?? "-") ? UserRole.Organization
             : roleIds.Contains(r.Student ?? "-") ? UserRole.Student
             : UserRole.None;
    }

    // ---------------------------------------------------------------- list

    private IQueryable<ApplicationUser> Filter(UsersQuery query, RoleIds r, bool applyRoleTab = true)
    {
        var q = _db.Users.AsQueryable();
        if (applyRoleTab)
        {
            q = query.Role switch
            {
                UserRoleTab.Students => InRole(q, r.Student),
                UserRoleTab.Organizations => InRole(q, r.Organization),
                UserRoleTab.Admins => InRole(q, r.Admin),
                _ => q
            };
        }
        if (query.Status is AccountState status)
            q = q.Where(u => u.Status == status);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var pattern = $"%{term}%";
            var digits = new string(term.Where(char.IsDigit).ToArray());
            var phonePattern = digits.Length >= 4 ? $"%{digits}%" : "\u0001"; // \u0001 never matches
            q = q.Where(u => EF.Functions.Like(u.DisplayName, pattern)
                          || EF.Functions.Like(u.Email, pattern)
                          || EF.Functions.Like(u.StudentId, pattern)
                          || EF.Functions.Like(u.CharterCode, pattern)
                          || EF.Functions.Like(u.Course, pattern)
                          || EF.Functions.Like(u.PhoneNumber, phonePattern));
        }
        return q;
    }

    private static IQueryable<ApplicationUser> Sort(IQueryable<ApplicationUser> q, UserSort sort) => sort switch
    {
        UserSort.Oldest => q.OrderBy(u => u.RegisteredAt == null).ThenBy(u => u.RegisteredAt).ThenBy(u => u.DisplayName),
        UserSort.Name => q.OrderBy(u => u.DisplayName.ToUpper()).ThenBy(u => u.Email),
        _ => q.OrderByDescending(u => u.RegisteredAt).ThenBy(u => u.DisplayName) // never-recorded dates last
    };

    private async Task<List<UserRow>> RowsAsync(IQueryable<ApplicationUser> q, RoleIds r, CancellationToken ct)
    {
        var raw = await q.Select(u => new
            {
                u.Id,
                u.DisplayName,
                u.Email,
                u.UserName,
                u.PhoneNumber,
                u.StudentId,
                u.CharterCode,
                u.Course,
                u.YearLevel,
                u.RegisteredAt,
                u.Status,
                IsAdmin = _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == r.Admin),
                IsOrganization = _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == r.Organization),
                IsStudent = _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == r.Student),
                LabCount = _db.Laboratories.Count(l => l.OrganizationId == u.Id)
            })
            .ToListAsync(ct);

        return raw.Select(u => new UserRow
        {
            Id = u.Id,
            Name = !string.IsNullOrWhiteSpace(u.DisplayName) ? u.DisplayName : u.Email ?? u.UserName ?? "User",
            Email = u.Email,
            PhoneNumber = u.PhoneNumber,
            Role = u.IsAdmin ? UserRole.Admin : u.IsOrganization ? UserRole.Organization : u.IsStudent ? UserRole.Student : UserRole.None,
            StudentId = u.StudentId,
            CharterCode = u.CharterCode,
            Course = u.Course,
            YearLevel = u.YearLevel,
            LabCount = u.LabCount,
            RegisteredAt = u.RegisteredAt,
            Status = u.Status
        }).ToList();
    }

    public async Task<UsersIndexViewModel> GetIndexAsync(UsersQuery query, string currentUserId, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var monthStartUtc = LocalTime.ToUtc(new DateTime(nowLocal.Year, nowLocal.Month, 1));
        var r = await RoleIdsAsync(ct);

        var members = Members(r);
        var stats = new UsersStats
        {
            Students = await InRole(_db.Users, r.Student).CountAsync(ct),
            Organizations = await InRole(_db.Users, r.Organization).CountAsync(ct),
            NewThisMonth = await members.CountAsync(u => u.RegisteredAt >= monthStartUtc, ct),
            Active = await members.CountAsync(u => u.Status == AccountState.Active, ct),
            Pending = await members.CountAsync(u => u.Status == AccountState.Pending, ct),
            Rejected = await members.CountAsync(u => u.Status == AccountState.Rejected, ct),
            Deactivated = await members.CountAsync(u => u.Status == AccountState.Deactivated, ct)
        };

        // Tab counts follow the search and status filter
        var tabCounts = new Dictionary<UserRoleTab, int>();
        foreach (var tab in Enum.GetValues<UserRoleTab>())
            tabCounts[tab] = await Filter(new UsersQuery { Role = tab, Status = query.Status, Search = query.Search }, r).CountAsync(ct);

        var total = tabCounts[query.Role];
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        query.Page = Math.Clamp(query.Page, 1, totalPages);

        var rows = await RowsAsync(Sort(Filter(query, r), query.Sort).Skip((query.Page - 1) * PageSize).Take(PageSize), r, ct);

        return new UsersIndexViewModel
        {
            Query = query,
            Stats = stats,
            TabCounts = tabCounts,
            Items = new PagedResult<UserRow> { Items = rows, Page = query.Page, PageSize = PageSize, TotalCount = total },
            CurrentUserId = currentUserId,
            NowLocal = nowLocal
        };
    }

    public async Task<byte[]> ExportCsvAsync(UsersQuery query, CancellationToken ct = default)
    {
        var r = await RoleIdsAsync(ct);
        var rows = await RowsAsync(Sort(Filter(query, r), query.Sort), r, ct);
        var ids = rows.Select(x => x.Id).ToList();
        var extra = await _db.Users.Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.BirthDate, u.Address, u.StatusNote })
            .ToListAsync(ct);
        var byId = extra.ToDictionary(x => x.Id);
        var today = DateOnly.FromDateTime(LocalTime.Now(_clock));

        var sb = new StringBuilder();
        sb.AppendLine("Name,Role,Student ID / Charter,Email,Contact Number,Course,Year Level,Age,Address,Laboratories Managed,Status,Status Note,Registered");
        foreach (var u in rows)
        {
            var e = byId.GetValueOrDefault(u.Id);
            var cells = new[]
            {
                u.Name,
                u.Role == UserRole.None ? "" : u.Role.ToString(),
                u.Code ?? "",
                u.Email ?? "",
                u.Phone,
                u.Course ?? "",
                AccountRules.YearLevelLabel(u.YearLevel) ?? "",
                e?.BirthDate is DateOnly b ? AccountRules.Age(b, today).ToString(Inv) : "",
                e?.Address ?? "",
                u.Role == UserRole.Organization ? u.LabCount.ToString(Inv) : "",
                u.Status.ToString(),
                e?.StatusNote ?? "",
                u.RegisteredAt is DateTime reg ? LocalTime.FromUtc(reg).ToString("yyyy-MM-dd HH:mm", Inv) : ""
            };
            sb.AppendLine(string.Join(",", cells.Select(DashboardCsvExporter.Escape)));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // ---------------------------------------------------------------- details

    public async Task<UserDetailsViewModel?> GetDetailsAsync(string id, string currentUserId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return null;

        var r = await RoleIdsAsync(ct);
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);

        var mine = _db.BorrowRequests.Where(b => b.BorrowerId == id);
        var recent = await mine
            .OrderByDescending(b => b.RequestedAt).ThenByDescending(b => b.Id)
            .Take(5)
            .Select(b => new
            {
                b.Id,
                Laboratory = b.Laboratory!.Name,
                FirstItem = b.Items.OrderBy(i => i.Id).Select(i => i.Equipment!.Name).FirstOrDefault(),
                ItemCount = b.Items.Count(),
                b.BorrowDate,
                b.Status,
                b.DueAtUtc
            })
            .ToListAsync(ct);

        return new UserDetailsViewModel
        {
            Id = user.Id,
            Name = UserDirectory.NameOf(user),
            Email = user.Email,
            Role = await RoleOfAsync(id, r, ct),
            FirstName = user.FirstName,
            LastName = user.LastName,
            StudentId = user.StudentId,
            Course = user.Course,
            YearLevel = user.YearLevel,
            BirthDate = user.BirthDate,
            Age = user.BirthDate is DateOnly b ? AccountRules.Age(b, today) : null,
            Address = user.Address,
            PhoneNumber = user.PhoneNumber,
            CharterCode = user.CharterCode,
            Status = user.Status,
            StatusNote = user.StatusNote,
            StatusChangedAt = user.StatusChangedAt,
            RegisteredAt = user.RegisteredAt,
            Laboratories = (await _db.Laboratories.Where(l => l.OrganizationId == id).OrderBy(l => l.Name)
                    .Select(l => new { l.Id, l.Name, l.Code }).ToListAsync(ct))
                .Select(l => new UserLab(l.Id, l.Name, l.Code)).ToList(),
            RequestsTotal = await mine.CountAsync(ct),
            OutNow = await mine.CountAsync(b => b.Status == BorrowRequestStatus.Borrowed, ct),
            OverdueNow = await mine.CountAsync(b => b.Status == BorrowRequestStatus.Borrowed && b.DueAtUtc < nowUtc, ct),
            ReturnedOnTime = await mine.CountAsync(b => b.Status == BorrowRequestStatus.Returned && b.ReturnedAt <= b.DueAtUtc, ct),
            ReturnedLate = await mine.CountAsync(b => b.Status == BorrowRequestStatus.Returned && b.ReturnedAt > b.DueAtUtc, ct),
            RecentRequests = recent.Select(b => new UserRequestRow(b.Id, b.Laboratory, b.FirstItem, b.ItemCount, b.BorrowDate,
                BorrowRules.DisplayStatus(b.Status, b.DueAtUtc, nowUtc))).ToList(),
            IsSelf = id == currentUserId,
            NowLocal = nowLocal
        };
    }

    // ---------------------------------------------------------------- edit

    private static AccountKind? KindOf(UserRole role) => role switch
    {
        UserRole.Student => AccountKind.Student,
        UserRole.Organization => AccountKind.Organization,
        _ => null
    };

    public async Task<UserEditForm?> GetEditFormAsync(string id, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return null;
        var kind = KindOf(await RoleOfAsync(id, await RoleIdsAsync(ct), ct));
        if (kind is null) return null; // admins and accounts without a role aren't edited here

        var p = AccountRules.ToProfile(user, kind.Value);
        return new UserEditForm
        {
            Id = user.Id,
            Name = UserDirectory.NameOf(user),
            Email = user.Email,
            Kind = p.Kind,
            FirstName = p.FirstName,
            LastName = p.LastName,
            StudentId = p.StudentId,
            Course = p.Course,
            YearLevel = p.YearLevel,
            BirthDate = p.BirthDate,
            Address = p.Address,
            PhoneNumber = p.PhoneNumber,
            OrganizationName = p.OrganizationName,
            CharterCode = p.CharterCode
        };
    }

    public async Task<UserActionResult> UpdateAsync(string id, UserEditForm form, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(id);
        if (user is null) return UserActionResult.Missing();
        var kind = KindOf(await RoleOfAsync(id, await RoleIdsAsync(ct), ct));
        if (kind is null) return new(UserActionOutcome.NotAllowed, "Only student and organization accounts can be edited here.");

        form.Kind = kind.Value; // the account type comes from the role, never from the form
        var today = DateOnly.FromDateTime(LocalTime.Now(_clock));
        var errors = AccountRules.ValidateProfile(form, today).ToList();
        errors.AddRange(await AccountUniqueness.CheckAsync(_db, form, exceptUserId: id, ct));
        if (errors.Count > 0)
            return new(UserActionOutcome.NotAllowed, "Please check the highlighted fields.", errors);

        AccountRules.ApplyProfile(form, user);
        var saved = await _users.UpdateAsync(user);
        if (!saved.Succeeded)
            return new(UserActionOutcome.NotAllowed, string.Join(" ", saved.Errors.Select(e => e.Description)));
        await _db.SaveChangesAsync(ct);

        await _alerts.NotifyAsync(NotificationType.AccountChange, "Account details changed",
            who => $"{who} edited {user.DisplayName}'s account details.", $"/Users/Details/{user.Id}", ct);
        return new(UserActionOutcome.Done, $"Saved {user.DisplayName}'s details.");
    }

    // ---------------------------------------------------------------- approve / reject / deactivate

    private async Task<(ApplicationUser? User, UserRole Role)> LoadAsync(string id, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(id);
        return user is null ? (null, UserRole.None) : (user, await RoleOfAsync(id, await RoleIdsAsync(ct), ct));
    }

    /// <param name="action">For the other Admins' alert: "approved", "rejected", "deactivated", "reactivated".</param>
    private async Task<UserActionResult> SaveStateAsync(ApplicationUser user, AccountState state, string? note, string message,
                                                       Notification? notice, bool signOut, string action, CancellationToken ct)
    {
        user.Status = state;
        user.StatusNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        user.StatusChangedAt = _clock.GetUtcNow().UtcDateTime;
        if (notice is not null) _db.Notifications.Add(notice);

        // A new security stamp signs the account out everywhere (within a minute).
        var saved = signOut ? await _users.UpdateSecurityStampAsync(user) : await _users.UpdateAsync(user);
        if (!saved.Succeeded)
            return new(UserActionOutcome.NotAllowed, string.Join(" ", saved.Errors.Select(e => e.Description)));
        await _db.SaveChangesAsync(ct);

        var name = UserDirectory.NameOf(user);
        var reason = user.StatusNote is null ? "" : $" Reason: {user.StatusNote}";
        await _alerts.NotifyAsync(NotificationType.AccountChange, $"Account {action}",
            who => $"{who} {action} {name}'s account.{reason}", $"/Users/Details/{user.Id}", ct);
        return new(UserActionOutcome.Done, message);
    }

    public async Task<UserActionResult> ApproveAsync(string id, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null) return UserActionResult.Missing();
        var name = UserDirectory.NameOf(user);
        if (role != UserRole.Organization)
            return new(UserActionOutcome.NotAllowed, "Only organization accounts need approval.");
        if (!AccountRules.CanApprove(user.Status))
            return new(UserActionOutcome.NotAllowed, $"{name} is {user.Status.ToString().ToLowerInvariant()}, so there is nothing to approve.");

        var notice = new Notification
        {
            UserId = user.Id,
            Type = NotificationType.AccountUpdate,
            Title = "Your organization account was approved",
            Message = "Welcome to LabTrack! You can now log in. The Admin will assign your laboratory.",
            CreatedAt = _clock.GetUtcNow().UtcDateTime
        };
        var result = await SaveStateAsync(user, AccountState.Active, null, $"Approved {name}. They can log in now.", notice, signOut: false, "approved", ct);
        if (result.Outcome == UserActionOutcome.Done) await _mail.CopyAsync(notice, ct: ct);
        return result;
    }

    public async Task<StatusChangeViewModel?> GetStatusChangeAsync(string id, bool deactivate, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null) return null;

        var warnings = new List<string>();
        if (deactivate)
        {
            var nowUtc = _clock.GetUtcNow().UtcDateTime;
            var outNow = await _db.BorrowRequests.CountAsync(b => b.BorrowerId == id && b.Status == BorrowRequestStatus.Borrowed, ct);
            var overdue = await _db.BorrowRequests.CountAsync(b => b.BorrowerId == id && b.Status == BorrowRequestStatus.Borrowed && b.DueAtUtc < nowUtc, ct);
            if (outNow > 0)
                warnings.Add($"{outNow} {(outNow == 1 ? "request is" : "requests are")} still out{(overdue > 0 ? $" ({overdue} overdue)" : "")}. The items still have to be returned.");
            var labs = await _db.Laboratories.Where(l => l.OrganizationId == id).OrderBy(l => l.Name).Select(l => l.Name).ToListAsync(ct);
            if (labs.Count > 0)
                warnings.Add($"Manages {string.Join(", ", labs)}. While deactivated, nobody can approve or record returns for {(labs.Count == 1 ? "it" : "them")}.");
        }

        return new StatusChangeViewModel
        {
            Id = user.Id,
            Name = UserDirectory.NameOf(user),
            Role = role,
            Deactivate = deactivate,
            Warnings = warnings
        };
    }

    public async Task<UserActionResult> RejectAsync(string id, string? reason, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null) return UserActionResult.Missing();
        var name = UserDirectory.NameOf(user);
        if (role != UserRole.Organization || !AccountRules.CanReject(user.Status))
            return new(UserActionOutcome.NotAllowed, $"{name} is not waiting for approval.");
        return await SaveStateAsync(user, AccountState.Rejected, reason, $"Rejected {name}'s registration.", null, signOut: false, "rejected", ct);
    }

    public async Task<UserActionResult> DeactivateAsync(string id, string? reason, string currentUserId, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null) return UserActionResult.Missing();
        var name = UserDirectory.NameOf(user);
        if (id == currentUserId || role is not (UserRole.Student or UserRole.Organization))
            return new(UserActionOutcome.NotAllowed, "Only student and organization accounts can be deactivated.");
        if (!AccountRules.CanDeactivate(user.Status))
            return new(UserActionOutcome.NotAllowed, $"{name} is not active.");
        return await SaveStateAsync(user, AccountState.Deactivated, reason, $"Deactivated {name}. They can't log in until reactivated.", null, signOut: true, "deactivated", ct);
    }

    public async Task<UserActionResult> ReactivateAsync(string id, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null) return UserActionResult.Missing();
        var name = UserDirectory.NameOf(user);
        if (role is not (UserRole.Student or UserRole.Organization) || !AccountRules.CanReactivate(user.Status))
            return new(UserActionOutcome.NotAllowed, $"{name} is not deactivated.");
        return await SaveStateAsync(user, AccountState.Active, null, $"Reactivated {name}. They can log in again.", null, signOut: false, "reactivated", ct);
    }

    // ---------------------------------------------------------------- password

    public async Task<ResetPasswordViewModel?> GetResetPasswordAsync(string id, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null || role is not (UserRole.Student or UserRole.Organization)) return null;
        return new ResetPasswordViewModel { Id = user.Id, Name = UserDirectory.NameOf(user), Email = user.Email };
    }

    public async Task<UserActionResult> ResetPasswordAsync(string id, string newPassword, CancellationToken ct = default)
    {
        var (user, role) = await LoadAsync(id, ct);
        if (user is null) return UserActionResult.Missing();
        if (role is not (UserRole.Student or UserRole.Organization))
            return new(UserActionOutcome.NotAllowed, "Only student and organization passwords can be reset here.");

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var result = await _users.ResetPasswordAsync(user, token, newPassword); // also signs out old sessions
        if (!result.Succeeded)
            return new(UserActionOutcome.NotAllowed, "Please choose a different password.",
                result.Errors.Select(e => new FieldError(nameof(ResetPasswordForm.NewPassword), e.Description)).ToList());

        // A forgotten password often comes with failed attempts: unlock the account too.
        await _users.SetLockoutEndDateAsync(user, null);
        await _users.ResetAccessFailedCountAsync(user);

        // The Admin knows this password: the person chooses their own at the next log-in.
        user.MustChangePassword = true;
        await _users.UpdateAsync(user);

        var name = UserDirectory.NameOf(user);
        await _alerts.NotifyAsync(NotificationType.AccountChange, "Password reset",
            who => $"{who} set a new password for {name}.", $"/Users/Details/{user.Id}", ct);
        return new(UserActionOutcome.Done, $"New password set for {name}. Give it to them in person; they choose their own when they log in.");
    }

    // ---------------------------------------------------------------- add organization

    public async Task<(OrganizationAddedViewModel? Added, IReadOnlyList<FieldError> Errors)> AddOrganizationAsync(AddOrganizationForm form, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var password = TemporaryPassword.New();
        // Same checks as Register: name, charter code (ORG-41), contact number, no duplicates
        var input = new RegisterInput
        {
            Kind = AccountKind.Organization,
            OrganizationName = form.OrganizationName,
            CharterCode = form.CharterCode,
            PhoneNumber = form.PhoneNumber,
            Email = form.Email?.Trim() ?? "",
            Password = password,
            ConfirmPassword = password,
            AgreeToRules = true
        };

        var errors = AccountRules.ValidateProfile(input, DateOnly.FromDateTime(LocalTime.FromUtc(nowUtc))).ToList();
        if (string.IsNullOrWhiteSpace(input.Email))
            errors.Add(new(nameof(form.Email), "Enter the organization's email."));
        else if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(input.Email))
            errors.Add(new(nameof(form.Email), "Enter a valid email address."));
        else if (await _users.FindByEmailAsync(input.Email) is not null)
            errors.Add(new(nameof(form.Email), "An account with this email already exists."));
        errors.AddRange(await AccountUniqueness.CheckAsync(_db, input, exceptUserId: null, ct));
        if (errors.Count > 0) return (null, errors);

        var user = new ApplicationUser
        {
            UserName = input.Email,
            Email = input.Email,
            EmailConfirmed = true,
            RegisteredAt = nowUtc,
            Status = AccountState.Active,       // the Admin made it: no approval needed
            StatusChangedAt = nowUtc,
            MustChangePassword = true           // and the privacy notice is agreed to at first log-in
        };
        AccountRules.ApplyProfile(input, user);

        var created = await _users.CreateAsync(user, password);
        if (!created.Succeeded)
            return (null, created.Errors.Select(e => new FieldError("", e.Description)).ToList());
        var added = await _users.AddToRoleAsync(user, DbSeeder.OrganizationRole);
        if (!added.Succeeded)
        {
            await _users.DeleteAsync(user);
            return (null, [new FieldError("", "The account could not be created. Please try again.")]);
        }

        var name = UserDirectory.NameOf(user);
        await _alerts.NotifyAsync(NotificationType.NewAccount, "Organization added",
            who => $"{who} added the organization {name} ({user.CharterCode}).", $"/Users/Details/{user.Id}", ct);
        return (new OrganizationAddedViewModel(user.Id, name, input.Email, password), []);
    }

    // ---------------------------------------------------------------- dashboard

    public async Task<PagedResult<RegistrationRowViewModel>> RecentRegistrationsAsync(AccountTypeFilter filter, int page, CancellationToken ct = default)
    {
        var r = await RoleIdsAsync(ct);
        var q = filter switch
        {
            AccountTypeFilter.Students => InRole(_db.Users, r.Student),
            AccountTypeFilter.Organizations => InRole(_db.Users, r.Organization),
            _ => Members(r)
        };

        var total = await q.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)DashboardPageSize));
        page = Math.Clamp(page, 1, pages);

        var rows = await RowsAsync(
            q.OrderBy(u => u.Status == AccountState.Pending ? 0 : 1)
             .ThenByDescending(u => u.RegisteredAt)
             .ThenBy(u => u.DisplayName)
             .Skip((page - 1) * DashboardPageSize).Take(DashboardPageSize), r, ct);

        return new PagedResult<RegistrationRowViewModel>
        {
            Items = rows.Select(u => new RegistrationRowViewModel
            {
                UserId = u.Id,
                Name = u.Name,
                Type = u.Role == UserRole.Organization ? AccountType.Organization : AccountType.Student,
                Code = u.Code ?? "—",
                Email = u.Email ?? "",
                RegisteredAt = u.RegisteredAt is DateTime reg ? LocalTime.FromUtc(reg) : null,
                Status = u.Status switch
                {
                    AccountState.Pending => AccountStatus.Pending,
                    AccountState.Active => AccountStatus.Active,
                    _ => AccountStatus.Inactive
                }
            }).ToList(),
            Page = page,
            PageSize = DashboardPageSize,
            TotalCount = total
        };
    }
}
