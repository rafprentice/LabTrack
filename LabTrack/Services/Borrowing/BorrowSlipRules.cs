using LabTrack.Models;

namespace LabTrack.Services.Borrowing;

/// <summary>The printable borrow slip (no database code, unit tested).</summary>
public static class BorrowSlipRules
{
    /// <summary>A slip makes sense once the lab approved the request (to bring at pick-up, or to keep as a record).</summary>
    public static bool CanPrint(BorrowRequestStatus status) =>
        status == BorrowRequestStatus.Approved || status == BorrowRequestStatus.Borrowed || status == BorrowRequestStatus.Returned;

    /// <summary>
    /// The pick-up code is printed only on the borrower's own slip, and only while it can still be used.
    /// The lab's copy never has it: the lab asks the student for it.
    /// </summary>
    public static bool ShowCode(bool forBorrower, string? code, bool canPickUp) =>
        forBorrower && !string.IsNullOrEmpty(code) && canPickUp;

    /// <summary>The file name the browser suggests for "Save as PDF", e.g. "LabTrack-BR-00012".</summary>
    public static string Title(string referenceNo) => $"LabTrack-{referenceNo}";
}
