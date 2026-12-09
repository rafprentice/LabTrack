using System.ComponentModel.DataAnnotations;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Validation;
using LabTrack.ViewModels.Accounts;
using LabTrack.ViewModels.Admin;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace LabTrack.ViewModels.Users;

/// <summary>Role tab on the Users page.</summary>
public enum UserRoleTab
{
    All,
    Students,
    Organizations,
    Admins
}

/// <summary>An account's role (from ASP.NET Core Identity).</summary>
public enum UserRole
{
    None,
    Student,
    Organization,
    Admin
}

public enum UserSort
{
    Newest,
    Oldest,
    Name
}

/// <summary>Search, filters, sort and page from the query string.</summary>
public class UsersQuery
{
    public UserRoleTab Role { get; set; } = UserRoleTab.All;
    public AccountState? Status { get; set; }
    public string? Search { get; set; }
    public UserSort Sort { get; set; } = UserSort.Newest;
    public int Page { get; set; } = 1;

    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || Status.HasValue;

    public RouteValueDictionary ToRouteValues(UserRoleTab? role = null, int? page = null)
    {
        var values = new RouteValueDictionary();
        var tab = role ?? Role;
        if (tab != UserRoleTab.All) values["role"] = tab.ToString();
        if (Status.HasValue) values["status"] = Status.Value.ToString();
        if (!string.IsNullOrWhiteSpace(Search)) values["search"] = Search.Trim();
        if (Sort != UserSort.Newest) values["sort"] = Sort.ToString();
        var p = role.HasValue && role != Role ? 1 : (page ?? Page);
        if (p > 1) values["page"] = p.ToString();
        return values;
    }
}

public class UserRow
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
    public UserRole Role { get; set; }
    public string? StudentId { get; set; }
    public string? CharterCode { get; set; }
    public string? Course { get; set; }
    public int? YearLevel { get; set; }
    public int LabCount { get; set; }
    public DateTime? RegisteredAt { get; set; }
    public AccountState Status { get; set; }

    public string? Code => Role == UserRole.Organization ? CharterCode : StudentId;
    public string Phone => PhoneNumberFormat.Display(PhoneNumber) ?? "";

    /// <summary>"BS Computer Engineering · 3rd Year", "Manages 1 laboratory", "Administrator".</summary>
    public string Subtitle => Role switch
    {
        UserRole.Student => string.Join(" · ", new[] { Course, AccountRules.YearLevelLabel(YearLevel) }.Where(s => !string.IsNullOrEmpty(s))) is { Length: > 0 } s ? s : "Student",
        UserRole.Organization => LabCount switch { 0 => "No laboratory yet", 1 => "Manages 1 laboratory", _ => $"Manages {LabCount} laboratories" },
        UserRole.Admin => "Administrator",
        _ => "No role"
    };
}

public class UsersStats
{
    public int Students { get; set; }
    public int Organizations { get; set; }
    public int Total => Students + Organizations;
    public int NewThisMonth { get; set; }
    public int Active { get; set; }
    public int Pending { get; set; }
    public int Rejected { get; set; }
    public int Deactivated { get; set; }
    public int Inactive => Rejected + Deactivated;
    public int ActivePercent => Total == 0 ? 0 : (int)Math.Round(Active * 100.0 / Total, MidpointRounding.AwayFromZero);
}

public class UsersIndexViewModel
{
    public UsersQuery Query { get; set; } = new();
    public UsersStats Stats { get; set; } = new();
    public Dictionary<UserRoleTab, int> TabCounts { get; set; } = new();
    public PagedResult<UserRow> Items { get; set; } = PagedResult<UserRow>.Empty(10);
    public string CurrentUserId { get; set; } = string.Empty;
    public DateTime NowLocal { get; set; }
}

public sealed record UserLab(int Id, string Name, string Code);

public sealed record UserRequestRow(int Id, string Laboratory, string? FirstItem, int ItemCount, DateOnly BorrowDate, BorrowStatus Status)
{
    public string ReferenceNo => BorrowRequest.FormatReference(Id);
}

public class UserDetailsViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public UserRole Role { get; set; }

    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? StudentId { get; set; }
    public string? Course { get; set; }
    public int? YearLevel { get; set; }
    public DateOnly? BirthDate { get; set; }
    public int? Age { get; set; }
    public string? Address { get; set; }
    public string? PhoneNumber { get; set; }
    public string? CharterCode { get; set; }

    public AccountState Status { get; set; }
    public string? StatusNote { get; set; }
    public DateTime? StatusChangedAt { get; set; }
    public DateTime? RegisteredAt { get; set; }

    public IReadOnlyList<UserLab> Laboratories { get; set; } = [];

    // Borrowing (as the borrower)
    public int RequestsTotal { get; set; }
    public int OutNow { get; set; }
    public int OverdueNow { get; set; }
    public int ReturnedOnTime { get; set; }
    public int ReturnedLate { get; set; }
    public IReadOnlyList<UserRequestRow> RecentRequests { get; set; } = [];

    public bool IsSelf { get; set; }
    public DateTime NowLocal { get; set; }

    public string Phone => PhoneNumberFormat.Display(PhoneNumber) ?? "—";
    public bool CanEdit => Role is UserRole.Student or UserRole.Organization;
    public bool CanApprove => Role == UserRole.Organization && AccountRules.CanApprove(Status);
    public bool CanReject => Role == UserRole.Organization && AccountRules.CanReject(Status);
    public bool CanDeactivate => CanEdit && !IsSelf && AccountRules.CanDeactivate(Status);
    public bool CanReactivate => CanEdit && AccountRules.CanReactivate(Status);
    public bool CanResetPassword => CanEdit;
}

/// <summary>The Admin's Edit page. The account type comes from the role and can't be changed here.</summary>
public class UserEditForm : ProfileInput
{
    [BindNever] public string Id { get; set; } = string.Empty;
    [BindNever] public string Name { get; set; } = string.Empty;
    [BindNever] public string? Email { get; set; }
}

/// <summary>Reason for rejecting or deactivating an account (optional).</summary>
public class StatusChangeForm
{
    [StringLength(300, ErrorMessage = "Use 300 characters or fewer.")]
    [Display(Name = "Reason")]
    public string? Reason { get; set; }
}

/// <summary>The confirm page for Reject / Deactivate.</summary>
public class StatusChangeViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public bool Deactivate { get; set; }   // false = reject a registration
    public StatusChangeForm Form { get; set; } = new();
    public IReadOnlyList<string> Warnings { get; set; } = [];
}

public class ResetPasswordForm
{
    [Required(ErrorMessage = "Enter a new password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Use at least 8 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Type the new password again.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "The passwords don't match.")]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ResetPasswordViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public ResetPasswordForm Form { get; set; } = new();
}

public enum UserActionOutcome
{
    Done,
    NotFound,
    NotAllowed
}

public sealed record UserActionResult(UserActionOutcome Outcome, string Message, IReadOnlyList<FieldError>? Errors = null)
{
    public static UserActionResult Missing() => new(UserActionOutcome.NotFound, "That account was not found.");
}

/// <summary>Users > Add organization: an active organization account with a temporary password.</summary>
public class AddOrganizationForm
{
    [Display(Name = "Organization name")]
    public string? OrganizationName { get; set; }

    [Display(Name = "Charter code")]
    public string? CharterCode { get; set; }

    [Display(Name = "Email")]
    public string? Email { get; set; }

    [Display(Name = "Contact number")]
    public string? PhoneNumber { get; set; }
}

/// <summary>Shown once after Add organization: the temporary password to give in person.</summary>
public sealed record OrganizationAddedViewModel(string Id, string Name, string Email, string TemporaryPassword);
