using LabTrack.Helpers;

namespace LabTrack.ViewModels.Admin;

/// <summary>One line in the "Recent Activity" timeline.</summary>
public class ActivityItemViewModel
{
    /// <summary>Who did it, e.g. "Luis Reyes". Shown in bold.</summary>
    public string ActorName { get; set; } = string.Empty;

    /// <summary>What they did, e.g. "requested". Shown in normal text.</summary>
    public string ActionText { get; set; } = string.Empty;

    /// <summary>What it was done to, e.g. "Digital Oscilloscope". Shown in blue.</summary>
    public string TargetText { get; set; } = string.Empty;

    /// <summary>Optional text after the target, e.g. "from Physics Lab".</summary>
    public string? TrailingText { get; set; }

    /// <summary>When it happened (local time).</summary>
    public DateTime OccurredAt { get; set; }

    public string ActorInitials => DisplayFormat.Initials(ActorName);
}

/// <summary>One row in the "Recent Borrow Requests" table.</summary>
public class BorrowRequestRowViewModel
{
    public int Id { get; set; }

    /// <summary>Request reference shown under the equipment, e.g. "BR-0012".</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    public string BorrowerName { get; set; } = string.Empty;
    public AccountType BorrowerType { get; set; }

    /// <summary>Student ID (8 digits, e.g. 26857575) or organization charter code.</summary>
    public string BorrowerCode { get; set; } = string.Empty;

    /// <summary>Name of the first requested item.</summary>
    public string FirstItemName { get; set; } = string.Empty;

    /// <summary>Total number of items in the request.</summary>
    public int ItemCount { get; set; }

    /// <summary>The lab (organization) that owns the equipment.</summary>
    public string LaboratoryName { get; set; } = string.Empty;

    public DateTime BorrowDate { get; set; }
    public DateTime DueDate { get; set; }
    public BorrowStatus Status { get; set; }

    public string BorrowerInitials => DisplayFormat.Initials(BorrowerName);
}

/// <summary>One row in the "Recent Registrations" table.</summary>
public class RegistrationRowViewModel
{
    /// <summary>ASP.NET Core Identity user id (a string GUID).</summary>
    public string UserId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public AccountType Type { get; set; }

    /// <summary>Student ID (8 digits, e.g. 26857575) or organization charter code (e.g. ORG-88).</summary>
    public string Code { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;
    /// <summary>Philippine time. Empty for accounts made before sign-up dates were recorded.</summary>
    public DateTime? RegisteredAt { get; set; }
    public AccountStatus Status { get; set; }

    public string Initials => DisplayFormat.Initials(Name);
}
