using LabTrack.Models;
using LabTrack.Services.Accounts;

namespace LabTrack.Services.Borrowing;

/// <summary>"Report a problem" on borrowed equipment (no database code, unit tested).</summary>
public static class ProblemRules
{
    public const int MessageMinLength = 5;
    public const int MessageMaxLength = 300;

    /// <summary>Enough to describe what's wrong without filling the lab's inbox.</summary>
    public const int MaxPerRequest = 5;

    /// <summary>Only while the items are out (borrowed or overdue).</summary>
    public static bool CanReport(BorrowRequestStatus status) => status == BorrowRequestStatus.Borrowed;

    public static List<FieldError> Validate(BorrowRequestStatus status, int alreadyReported, int? equipmentId,
        IReadOnlyCollection<int> requestEquipmentIds, string? message)
    {
        if (!CanReport(status))
            return [new("", "You can report a problem only while you have the items.")];
        if (alreadyReported >= MaxPerRequest)
            return [new("", $"This request already has {MaxPerRequest} reports. Tell the lab in person when you return the items.")];

        var errors = new List<FieldError>();
        if (equipmentId is int id && !requestEquipmentIds.Contains(id))
            errors.Add(new("EquipmentId", "Choose one of the items in this request."));
        var text = AccountRules.Tidy(message);
        if (string.IsNullOrEmpty(text) || text.Length < MessageMinLength)
            errors.Add(new("Message", "Say what's wrong, e.g. \"The probe is loose\"."));
        else if (text.Length > MessageMaxLength)
            errors.Add(new("Message", $"Use {MessageMaxLength} characters or fewer."));
        return errors;
    }
}
