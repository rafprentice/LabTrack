using System.Globalization;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Email;
using LabTrack.Services.Inventory;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels.Borrowing;
using LabTrack.ViewModels.Students;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Borrowing;

public sealed record WorkflowResult(bool Ok, string Message, int? Id = null, bool NotFound = false, IReadOnlyList<FieldError>? Errors = null)
{
    public static WorkflowResult Done(string message, int? id = null) => new(true, message, id);
    public static WorkflowResult Fail(string message) => new(false, message);
    public static WorkflowResult Missing() => new(false, "That request was not found.", NotFound: true);
}

/// <summary>
/// Making and handling borrow requests.
/// Student: browse a laboratory, request items for today (until the return time), change a pending request,
/// request again from a past one, cancel before pick-up.
/// Laboratory (its organization, or the Admin for labs without one): approve, reject, cancel an approval,
/// record the pick-up and the return. Approvals nobody picks up end at the return time (BorrowNotifier).
/// Stock: units approved for today are held for that request; units leave the shelf at pick-up and come back at return.
/// </summary>
public interface IBorrowingWorkflow
{
    Task<RequestCatalogViewModel> GetCatalogAsync(string studentId, int? labId, RequestForm? form = null, CancellationToken ct = default);
    Task<(RequestReviewViewModel? Review, RequestCatalogViewModel Catalog, IReadOnlyList<FieldError> Errors)> ReviewAsync(string studentId, RequestForm form, CancellationToken ct = default);
    Task<WorkflowResult> SubmitAsync(string studentId, RequestForm form, CancellationToken ct = default);
    Task<WorkflowResult> CancelAsync(string studentId, int id, CancellationToken ct = default);

    /// <summary>The borrower tells the lab something is wrong with borrowed equipment (while it's out).</summary>
    Task<WorkflowResult> ReportProblemAsync(string borrowerId, int requestId, int? equipmentId, string? message, CancellationToken ct = default);

    /// <summary>The form filled with one of the student's pending requests (same laboratory). Null = not theirs.</summary>
    Task<RequestCatalogViewModel?> GetEditAsync(string studentId, int id, CancellationToken ct = default);

    /// <summary>A new request filled from a past one: same laboratory, items (up to what's left today) and purpose.</summary>
    Task<RequestCatalogViewModel?> RequestAgainAsync(string studentId, int id, CancellationToken ct = default);

    Task<WorkflowResult> ApproveAsync(int id, UserScope scope, CancellationToken ct = default);
    Task<WorkflowResult> RejectAsync(int id, string? note, UserScope scope, CancellationToken ct = default);
    Task<WorkflowResult> CancelApprovalAsync(int id, string? reason, UserScope scope, CancellationToken ct = default);
    /// <summary>Hand the items over. The student's pick-up code must match (requests approved before codes existed need none).</summary>
    Task<WorkflowResult> PickUpAsync(int id, string? code, UserScope scope, CancellationToken ct = default);

    /// <summary>Everything is back and fine (the one-click return).</summary>
    Task<WorkflowResult> ReturnAsync(int id, UserScope scope, CancellationToken ct = default);

    /// <summary>Record what came back: per item, how many fine, damaged or missing. Can be done in parts.</summary>
    Task<WorkflowResult> RecordReturnAsync(int id, ReturnForm form, UserScope scope, CancellationToken ct = default);

    /// <summary>Dashboard: approved requests the student can collect today.</summary>
    Task<IReadOnlyList<PickUpCard>> ReadyToPickUpAsync(string studentId, CancellationToken ct = default);

    /// <summary>The lab's Today page: to approve, to hand out, out now, overdue (labs this user handles).</summary>
    Task<LabTodayViewModel> GetTodayAsync(UserScope scope, int? labId, CancellationToken ct = default);

    /// <summary>Changes whenever something the student sees changes (live refresh).</summary>
    Task<string> StudentStampAsync(string studentId, CancellationToken ct = default);

    /// <summary>Changes whenever something on the lab's Today page changes (live refresh).</summary>
    Task<string> LabStampAsync(UserScope scope, int? labId, CancellationToken ct = default);
}

public class BorrowingWorkflow : IBorrowingWorkflow
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;
    private readonly IAdminAlerts _alerts;
    private readonly ILabCalendarService _calendar;
    private readonly INotificationMailer _mail;
    private readonly ILogger<BorrowingWorkflow> _logger;

    public BorrowingWorkflow(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options, IAdminAlerts alerts,
                             ILabCalendarService calendar, INotificationMailer mail, ILogger<BorrowingWorkflow> logger)
    {
        _db = db;
        _mail = mail;
        _calendar = calendar;
        _clock = clock;
        _options = options.Value;
        _alerts = alerts;
        _logger = logger;
    }

    private string ReturnLabel => BorrowRules.FormatTime(_options.ReturnTimeOfDay);
    private DateTime NowUtc => _clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => DateOnly.FromDateTime(LocalTime.FromUtc(NowUtc));

    // ======================================================================== student: catalog

    /// <summary>Units approved for today and not yet picked up, per equipment item (optionally leaving one request out).</summary>
    private async Task<Dictionary<int, int>> ReservedTodayAsync(DateOnly today, int? exceptRequestId, CancellationToken ct)
    {
        var except = exceptRequestId ?? 0;
        var rows = await _db.BorrowRequestItems
            .Where(i => i.BorrowRequest!.Status == BorrowRequestStatus.Approved && i.BorrowRequest.BorrowDate == today
                     && i.BorrowRequestId != except)
            .Select(i => new { i.EquipmentId, i.Quantity })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.EquipmentId).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));
    }

    /// <summary>Every laboratory with what can be borrowed today, and why it's closed today (if it is).</summary>
    private async Task<List<LabChoice>> LabsAsync(Dictionary<int, int> reserved, CancellationToken ct)
    {
        var labs = await _db.Laboratories.OrderBy(l => l.Name)
            .Select(l => new
            {
                l.Id, l.Name, l.Code, l.Location,
                Org = l.Organization == null ? null : (l.Organization.DisplayName != "" ? l.Organization.DisplayName : l.Organization.Email),
                Stock = l.Equipment.Select(e => new { e.Id, e.AvailableQuantity, e.Condition }).ToList()
            })
            .ToListAsync(ct);
        var closed = await _calendar.ClosedReasonsAsync(labs.Select(l => l.Id).ToList(), Today, ct);
        return labs.Select(l => new LabChoice(l.Id, l.Name, l.Code, l.Location, l.Org ?? "the Admin", l.Stock.Count,
                l.Stock.Sum(e => BorrowWorkflowRules.Requestable(e.AvailableQuantity, reserved.GetValueOrDefault(e.Id), e.Condition)),
                closed.GetValueOrDefault(l.Id)))
            .ToList();
    }

    private async Task<List<RequestableItem>> ItemsAsync(int labId, Dictionary<int, int> reserved, CancellationToken ct)
    {
        var items = await _db.Equipment.Where(e => e.LaboratoryId == labId)
            .OrderBy(e => e.Name)
            .Select(e => new { e.Id, e.Name, Category = e.Category!.Name, e.Brand, e.Model, e.PhotoPath, e.Description, e.Condition, e.AvailableQuantity })
            .ToListAsync(ct);
        return items.Select(e => new RequestableItem(e.Id, e.Name, e.Category,
                string.Join(" ", new[] { e.Brand, e.Model }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } bm ? bm : null,
                e.PhotoPath, e.Description, e.Condition,
                BorrowWorkflowRules.Requestable(e.AvailableQuantity, reserved.GetValueOrDefault(e.Id), e.Condition)))
            .ToList();
    }

    /// <summary>Overdue items first, then the cut-off time. Null = the student can send a request.</summary>
    private async Task<(string Title, string Message, int? RequestId)?> BlockAsync(string studentId, CancellationToken ct)
    {
        var nowUtc = NowUtc;
        var overdue = await _db.BorrowRequests
            .Where(r => r.BorrowerId == studentId && r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc < nowUtc)
            .OrderBy(r => r.DueAtUtc)
            .Select(r => new { r.Id, Lab = r.Laboratory!.Name })
            .FirstOrDefaultAsync(ct);
        if (overdue is not null)
            return ($"Return {BorrowRequest.FormatReference(overdue.Id)} first",
                    $"You have overdue items from {overdue.Lab}. You can request equipment again once they are returned.", overdue.Id);

        if (!BorrowWorkflowRules.IsOpen(LocalTime.FromUtc(nowUtc), _options.ReturnTimeOfDay))
            return ($"Requests for today closed at {ReturnLabel}",
                    $"Everything borrowed must be back by {ReturnLabel}, so new requests open again tomorrow.", null);

        return null;
    }

    public async Task<RequestCatalogViewModel> GetCatalogAsync(string studentId, int? labId, RequestForm? form = null, CancellationToken ct = default)
    {
        var today = Today;
        var nowUtc = NowUtc;

        // Changing one of the student's pending requests: the laboratory stays the same.
        string? editProblem = null;
        string? editingReference = null;
        if (form?.EditingId is int editId)
        {
            var target = await _db.BorrowRequests.Where(r => r.Id == editId && r.BorrowerId == studentId)
                .Select(r => new { r.Id, r.LaboratoryId, r.Status, r.BorrowDate, r.DueAtUtc })
                .FirstOrDefaultAsync(ct);
            if (target is null)
            {
                editProblem = "That request was not found.";
            }
            else
            {
                labId = target.LaboratoryId;
                editingReference = BorrowRequest.FormatReference(target.Id);
                if (!BorrowWorkflowRules.CanEdit(target.Status, target.BorrowDate, today, target.DueAtUtc, nowUtc))
                    editProblem = target.Status == BorrowRequestStatus.Pending
                        ? $"{editingReference} can't be changed anymore: requests for that day are closed."
                        : $"{editingReference} can't be changed anymore: it is {target.Status.ToString().ToLowerInvariant()} now.";
            }
        }

        var reserved = await ReservedTodayAsync(today, null, ct);
        var labs = await LabsAsync(reserved, ct);
        var lab = labs.FirstOrDefault(l => l.Id == (labId ?? form?.LabId))
                  ?? labs.FirstOrDefault(l => l.Items > 0 && !l.IsClosed) ?? labs.FirstOrDefault(l => l.Items > 0) ?? labs.FirstOrDefault();
        var items = lab is null ? [] : await ItemsAsync(lab.Id, reserved, ct);
        // The student's own blocks (overdue items, after the return time) first, then the laboratory being closed today
        var block = await BlockAsync(studentId, ct)
                    ?? (lab?.ClosedToday is string why
                        ? ($"{lab.Name} is closed today", $"No borrowing from {lab.Name} today: {why}. Choose another laboratory, or come back on its next open day.", (int?)null)
                        : null);

        // Keep only what belongs to this laboratory (switching labs starts a new request).
        var kept = new RequestForm { LabId = lab?.Id ?? 0, Purpose = form?.Purpose, EditingId = form?.EditingId };
        if (form is not null && lab is not null && form.LabId == lab.Id)
            foreach (var i in items)
                if (form.QuantityOf(i.Id) > 0) kept.Qty[i.Id] = form.QuantityOf(i.Id);

        var editing = editingReference is not null && lab is not null;
        return new RequestCatalogViewModel
        {
            Labs = editing ? labs.Where(l => l.Id == lab!.Id).ToList() : labs,
            Lab = lab,
            EditingId = editing ? form!.EditingId : null,
            EditingReference = editingReference,
            EditProblem = editProblem,
            Items = items,
            Categories = items.Select(i => i.Category).Distinct().OrderBy(c => c).ToList(),
            Form = kept,
            BlockedTitle = block?.Title,
            BlockedMessage = block?.Message,
            BlockingRequestId = block?.RequestId,
            ReturnTimeLabel = ReturnLabel,
            NowLocal = LocalTime.FromUtc(NowUtc)
        };
    }

    private static List<CartLine> Lines(RequestForm form, IReadOnlyList<RequestableItem> items) =>
        items.Where(i => form.QuantityOf(i.Id) != 0)
             .Select(i => new CartLine(i.Id, i.Name, form.QuantityOf(i.Id), i.Requestable, i.Condition))
             .ToList();

    private static List<FieldError> Check(RequestCatalogViewModel catalog, RequestForm form)
    {
        if (catalog.EditProblem is not null) return [new("", catalog.EditProblem)];
        if (catalog.IsBlocked) return [new("", $"{catalog.BlockedTitle}. {catalog.BlockedMessage}")];
        if (catalog.Lab is null || catalog.Lab.Id != form.LabId) return [new("", "Choose a laboratory from the list.")];

        // Quantities for equipment that isn't in this laboratory (a tampered or out-of-date form)
        var known = catalog.Items.Select(i => i.Id).ToHashSet();
        if (form.Qty.Any(q => q.Value != 0 && !known.Contains(q.Key)))
            return [new("", "Some items aren't in this laboratory. Choose items from the list again.")];
        return BorrowWorkflowRules.Validate(Lines(form, catalog.Items), form.Purpose);
    }

    public async Task<(RequestReviewViewModel? Review, RequestCatalogViewModel Catalog, IReadOnlyList<FieldError> Errors)> ReviewAsync(
        string studentId, RequestForm form, CancellationToken ct = default)
    {
        var catalog = await GetCatalogAsync(studentId, form.LabId, form, ct);
        catalog.Form.Purpose = form.Purpose;
        var errors = Check(catalog, form);
        if (errors.Count > 0) return (null, catalog, errors);

        return (new RequestReviewViewModel
        {
            Lab = catalog.Lab!,
            Lines = catalog.Items.Where(i => form.QuantityOf(i.Id) > 0).Select(i => (i, form.QuantityOf(i.Id))).ToList(),
            Form = catalog.Form,
            ReturnTimeLabel = catalog.ReturnTimeLabel,
            NowLocal = catalog.NowLocal,
            EditingReference = catalog.EditingReference
        }, catalog, errors);
    }

    // ======================================================================== student: submit / cancel

    public async Task<WorkflowResult> SubmitAsync(string studentId, RequestForm form, CancellationToken ct = default)
    {
        var catalog = await GetCatalogAsync(studentId, form.LabId, form, ct);
        var errors = Check(catalog, form);
        if (errors.Count > 0) return new(false, errors[0].Message, Errors: errors);

        var nowUtc = NowUtc;
        var today = Today;
        var lines = catalog.Items.Where(i => form.QuantityOf(i.Id) > 0).Select(i => (i.Id, i.Name, Quantity: form.QuantityOf(i.Id))).ToList();
        if (catalog.EditingId is int editId) return await UpdateAsync(studentId, editId, catalog, lines, form.Purpose!.Trim(), ct);

        var request = new BorrowRequest
        {
            BorrowerId = studentId,
            BorrowerType = BorrowerType.Student,
            LaboratoryId = catalog.Lab!.Id,
            Purpose = form.Purpose!.Trim(),
            BorrowDate = today,
            DueAtUtc = BorrowRules.DueAtUtc(today, _options.ReturnTimeOfDay),
            Status = BorrowRequestStatus.Pending,
            RequestedAt = nowUtc,
            UpdatedAt = nowUtc,
            Items = lines.Select(l => new BorrowRequestItem { EquipmentId = l.Id, Quantity = l.Quantity }).ToList()
        };
        _db.BorrowRequests.Add(request);
        await _db.SaveChangesAsync(ct);

        var student = await NameAsync(studentId, ct);
        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Name, l.Quantity)).ToList());
        var reference = BorrowRequest.FormatReference(request.Id);
        await TellLabAsync(request.Id, catalog.Lab.Id, $"New request {reference}",
            $"{student} asks for {items} from {catalog.Lab.Name} today. Purpose: {AlertText.Fit(request.Purpose, 120)}", ct);

        return WorkflowResult.Done(
            $"Request {reference} was sent to {catalog.Lab.ManagedBy}. You'll get a notification when it's approved.", request.Id);
    }

    public async Task<WorkflowResult> CancelAsync(string studentId, int id, CancellationToken ct = default)
    {
        var request = await _db.BorrowRequests.FirstOrDefaultAsync(r => r.Id == id && r.BorrowerId == studentId, ct);
        if (request is null) return WorkflowResult.Missing();
        if (!BorrowWorkflowRules.CanCancel(request.Status))
            return WorkflowResult.Fail(request.Status == BorrowRequestStatus.Borrowed
                ? "You already picked these items up. Return them to the laboratory instead."
                : "This request can no longer be cancelled.");

        var nowUtc = NowUtc;
        request.Status = BorrowRequestStatus.Cancelled;
        request.CancelledAt = nowUtc;
        request.UpdatedAt = nowUtc;
        await _db.SaveChangesAsync(ct);

        var (labName, _, _) = await LabAsync(request.LaboratoryId, ct);
        await TellLabAsync(id, request.LaboratoryId, $"{request.ReferenceNo} was cancelled",
            $"{await NameAsync(studentId, ct)} cancelled the request for {await ItemsTextAsync(id, ct)} from {labName}.", ct);
        return WorkflowResult.Done($"{request.ReferenceNo} was cancelled.", id);
    }

    /// <summary>Saves the new items, quantities and purpose of a pending request, and tells the laboratory.</summary>
    private async Task<WorkflowResult> UpdateAsync(string studentId, int id, RequestCatalogViewModel catalog,
        List<(int Id, string Name, int Quantity)> lines, string purpose, CancellationToken ct)
    {
        var request = await _db.BorrowRequests.FirstOrDefaultAsync(r => r.Id == id && r.BorrowerId == studentId, ct);
        if (request is null) return WorkflowResult.Missing();

        var old = await _db.BorrowRequestItems.Where(i => i.BorrowRequestId == id).ToListAsync(ct);
        var unchanged = request.Purpose == purpose && old.Count == lines.Count
                        && old.All(o => lines.Any(l => l.Id == o.EquipmentId && l.Quantity == o.Quantity));
        if (unchanged) return WorkflowResult.Done("Nothing changed.", id);

        foreach (var item in old)
        {
            var match = lines.FirstOrDefault(l => l.Id == item.EquipmentId);
            if (match.Quantity > 0) item.Quantity = match.Quantity;
            else _db.BorrowRequestItems.Remove(item);
        }
        foreach (var l in lines.Where(l => old.All(o => o.EquipmentId != l.Id)))
            _db.BorrowRequestItems.Add(new BorrowRequestItem { BorrowRequestId = id, EquipmentId = l.Id, Quantity = l.Quantity });

        request.Purpose = purpose;
        request.UpdatedAt = NowUtc;
        await _db.SaveChangesAsync(ct);

        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Name, l.Quantity)).ToList());
        await TellLabAsync(id, catalog.Lab!.Id, $"{request.ReferenceNo} was changed",
            $"{await NameAsync(studentId, ct)} changed the request: now {items} from {catalog.Lab.Name}. Purpose: {AlertText.Fit(purpose, 120)}", ct);
        return WorkflowResult.Done($"{request.ReferenceNo} was updated. {Capital(catalog.Lab.ManagedBy)} sees the new list.", id);
    }

    public async Task<RequestCatalogViewModel?> GetEditAsync(string studentId, int id, CancellationToken ct = default)
    {
        var source = await _db.BorrowRequests.Where(r => r.Id == id && r.BorrowerId == studentId)
            .Select(r => new { r.LaboratoryId, r.Purpose, Items = r.Items.Select(i => new { i.EquipmentId, i.Quantity }).ToList() })
            .FirstOrDefaultAsync(ct);
        if (source is null) return null;

        var form = new RequestForm { LabId = source.LaboratoryId, Purpose = source.Purpose, EditingId = id };
        foreach (var i in source.Items) form.Qty[i.EquipmentId] = i.Quantity;
        return await GetCatalogAsync(studentId, source.LaboratoryId, form, ct);
    }

    public async Task<RequestCatalogViewModel?> RequestAgainAsync(string studentId, int id, CancellationToken ct = default)
    {
        var source = await _db.BorrowRequests.Where(r => r.Id == id && r.BorrowerId == studentId)
            .Select(r => new
            {
                r.LaboratoryId, r.Purpose,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new { i.EquipmentId, i.Quantity, i.Equipment!.Name }).ToList()
            })
            .FirstOrDefaultAsync(ct);
        if (source is null) return null;

        var reference = BorrowRequest.FormatReference(id);
        var catalog = await GetCatalogAsync(studentId, source.LaboratoryId, null, ct);
        if (catalog.Lab is null || catalog.Lab.Id != source.LaboratoryId)
        {
            catalog.Notice = $"The laboratory of {reference} is no longer in LabTrack. Choose another one.";
            return catalog;
        }

        // Same items, but never more than what's left today (or 5).
        var changes = new List<string>();
        foreach (var line in source.Items)
        {
            var item = catalog.Items.FirstOrDefault(i => i.Id == line.EquipmentId);
            if (item is null || !item.CanRequest)
            {
                changes.Add($"{line.Name} isn't available today");
                continue;
            }
            var qty = Math.Min(line.Quantity, item.Max);
            if (qty < line.Quantity) changes.Add($"{line.Name} lowered to ×{qty}");
            catalog.Form.Qty[item.Id] = qty;
        }
        catalog.Form.Purpose = source.Purpose;
        catalog.Notice = changes.Count == 0
            ? $"Copied from {reference}. Check the items and the purpose, then review."
            : $"Copied from {reference}. {string.Join("; ", changes)}.";
        return catalog;
    }

    public async Task<WorkflowResult> ReportProblemAsync(string borrowerId, int requestId, int? equipmentId, string? message, CancellationToken ct = default)
    {
        var request = await _db.BorrowRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.BorrowerId == borrowerId, ct);
        if (request is null) return WorkflowResult.Missing();

        var count = await _db.ProblemReports.CountAsync(x => x.BorrowRequestId == requestId, ct);
        var itemIds = await _db.BorrowRequestItems.Where(i => i.BorrowRequestId == requestId).Select(i => i.EquipmentId).ToListAsync(ct);
        var errors = ProblemRules.Validate(request.Status, count, equipmentId, itemIds, message);
        if (errors.Count > 0) return new(false, errors[0].Message, Errors: errors);

        var text = AccountRules.Tidy(message)!;
        _db.ProblemReports.Add(new ProblemReport
        {
            BorrowRequestId = requestId,
            EquipmentId = equipmentId,
            ReportedById = borrowerId,
            Message = text,
            CreatedAt = NowUtc
        });
        request.UpdatedAt = NowUtc;
        await _db.SaveChangesAsync(ct);

        var item = equipmentId is int eq ? await _db.Equipment.Where(e => e.Id == eq).Select(e => e.Name).FirstOrDefaultAsync(ct) : null;
        await TellLabAsync(requestId, request.LaboratoryId, $"Problem reported on {request.ReferenceNo}",
            $"{await NameAsync(borrowerId, ct)}: {(item is null ? "" : $"{item}: ")}“{text}”", ct, NotificationType.ProblemReported);
        return WorkflowResult.Done("Thanks. The lab was told, and it will check the equipment when you return it.", requestId);
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    // ======================================================================== laboratory actions

    /// <summary>The request, if this user handles its laboratory. Organizations can't even see other labs' requests.</summary>
    private async Task<(BorrowRequest? Request, string? Error, bool NotFound)> ManagedAsync(int id, UserScope scope, CancellationToken ct)
    {
        var request = await _db.BorrowRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (request is null) return (null, null, true);
        var lab = await _db.Laboratories.Where(l => l.Id == request.LaboratoryId)
            .Select(l => new { l.Name, l.OrganizationId, Org = l.Organization == null ? null : l.Organization.DisplayName })
            .FirstOrDefaultAsync(ct);
        if (lab is null) return (null, null, true);

        if (BorrowWorkflowRules.CanManage(lab.OrganizationId, scope.UserId, scope.IsAdmin)) return (request, null, false);
        if (!scope.IsAdmin) return (null, null, true);
        return (null, $"Only {lab.Org ?? "its organization"} can handle requests for {lab.Name}.", false);
    }

    private async Task<List<(Equipment Equipment, int Quantity)>> LinesAsync(int requestId, CancellationToken ct)
    {
        var lines = await _db.BorrowRequestItems.Where(i => i.BorrowRequestId == requestId).OrderBy(i => i.Id)
            .Select(i => new { i.EquipmentId, i.Quantity }).ToListAsync(ct);
        var ids = lines.Select(l => l.EquipmentId).ToList();
        var equipment = await _db.Equipment.Where(e => ids.Contains(e.Id)).ToListAsync(ct);
        return lines.Select(l => (equipment.First(e => e.Id == l.EquipmentId), l.Quantity)).ToList();
    }

    public async Task<WorkflowResult> ApproveAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);

        var nowUtc = NowUtc;
        var today = Today;
        if (!BorrowWorkflowRules.CanApprove(request.Status, request.BorrowDate, today, request.DueAtUtc, nowUtc))
            return WorkflowResult.Fail(request.Status != BorrowRequestStatus.Pending
                ? "This request was already handled."
                : $"This request was for {request.BorrowDate.ToString("MMM dd", CultureInfo.InvariantCulture)} and can't be approved anymore. Reject it instead.");

        // Enough left on the shelf, after the other requests already approved for today?
        var reserved = await ReservedTodayAsync(today, id, ct);
        var lines = await LinesAsync(id, ct);
        foreach (var (e, qty) in lines)
        {
            var left = BorrowWorkflowRules.Requestable(e.AvailableQuantity, reserved.GetValueOrDefault(e.Id), e.Condition);
            if (qty > left)
                return WorkflowResult.Fail(left == 0
                    ? $"There is no {e.Name} left to lend today. Reject the request or wait for returns."
                    : $"Only {left} {e.Name} left to lend today ({qty} requested). Reject the request or wait for returns.");
        }

        request.Status = BorrowRequestStatus.Approved;
        request.DecidedAt = nowUtc;
        request.DecidedById = scope.UserId;
        request.UpdatedAt = nowUtc;
        request.PickUpCode = ReturnCheckRules.NewPickUpCode();

        var (labName, location, _) = await LabAsync(request.LaboratoryId, ct);
        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Equipment.Name, l.Quantity)).ToList());
        var told = Tell(request, NotificationType.RequestUpdate, "Request approved",
            $"{request.ReferenceNo}: pick up {items} at {labName}{(location is null ? "" : $" ({location})")} today. " +
            $"Show pick-up code {ReturnCheckRules.FormatCode(request.PickUpCode)} and return everything by {ReturnLabel}.");
        await _db.SaveChangesAsync(ct);
        await _mail.CopyAsync(told, request.PickUpCode, ct);

        var borrower = await NameAsync(request.BorrowerId, ct);
        await _alerts.NotifyAsync(NotificationType.RequestDecision, $"{request.ReferenceNo} approved",
            who => $"{who} approved {borrower}'s request for {items} from {labName}.", $"/BorrowRequests/Details/{id}", ct);
        return WorkflowResult.Done($"Approved {request.ReferenceNo}. {borrower} can pick the items up now.", id);
    }

    public async Task<WorkflowResult> RejectAsync(int id, string? note, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);
        if (!BorrowWorkflowRules.CanReject(request.Status)) return WorkflowResult.Fail("This request was already handled.");

        var reason = AccountRules.Tidy(note);
        if (string.IsNullOrEmpty(reason))
            return new(false, "Give the student a reason.", Errors: [new("note", "Give the student a reason.")]);
        if (reason.Length > BorrowWorkflowRules.NoteMaxLength)
            return new(false, $"Use {BorrowWorkflowRules.NoteMaxLength} characters or fewer.", Errors: [new("note", $"Use {BorrowWorkflowRules.NoteMaxLength} characters or fewer.")]);

        var nowUtc = NowUtc;
        request.Status = BorrowRequestStatus.Rejected;
        request.DecisionNote = reason;
        request.DecidedAt = nowUtc;
        request.DecidedById = scope.UserId;
        request.UpdatedAt = nowUtc;

        var (labName, _, _) = await LabAsync(request.LaboratoryId, ct);
        var items = await ItemsTextAsync(id, ct);
        var told = Tell(request, NotificationType.RequestUpdate, "Request not approved",
            $"{request.ReferenceNo} for {items} from {labName} was not approved: {reason}");
        await _db.SaveChangesAsync(ct);
        await _mail.CopyAsync(told, ct: ct);

        var borrower = await NameAsync(request.BorrowerId, ct);
        await _alerts.NotifyAsync(NotificationType.RequestDecision, $"{request.ReferenceNo} rejected",
            who => $"{who} rejected {borrower}'s request for {items} from {labName}. Reason: {reason}", $"/BorrowRequests/Details/{id}", ct);
        return WorkflowResult.Done($"Rejected {request.ReferenceNo}. {borrower} was told why.", id);
    }

    public async Task<WorkflowResult> CancelApprovalAsync(int id, string? reason, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);
        if (!BorrowWorkflowRules.CanLabCancel(request.Status))
            return WorkflowResult.Fail("Only an approved request that hasn't been picked up can be cancelled.");

        var note = AccountRules.Tidy(reason);
        if (string.IsNullOrEmpty(note))
            return new(false, "Give the student a reason.", Errors: [new("reason", "Give the student a reason.")]);
        if (note.Length > BorrowWorkflowRules.NoteMaxLength)
            return new(false, $"Use {BorrowWorkflowRules.NoteMaxLength} characters or fewer.", Errors: [new("reason", $"Use {BorrowWorkflowRules.NoteMaxLength} characters or fewer.")]);

        var nowUtc = NowUtc;
        request.Status = BorrowRequestStatus.Cancelled;
        request.CancelledAt = nowUtc;
        request.UpdatedAt = nowUtc;
        request.DecisionNote = note;

        var (labName, _, _) = await LabAsync(request.LaboratoryId, ct);
        var items = await ItemsTextAsync(id, ct);
        var told = Tell(request, NotificationType.RequestUpdate, "Request cancelled by the lab",
            $"{request.ReferenceNo} for {items} from {labName} was cancelled: {note}");
        await _db.SaveChangesAsync(ct);
        await _mail.CopyAsync(told, ct: ct);

        var borrower = await NameAsync(request.BorrowerId, ct);
        await _alerts.NotifyAsync(NotificationType.RequestDecision, $"{request.ReferenceNo} approval cancelled",
            who => $"{who} cancelled the approval of {borrower}'s request for {items} from {labName}. Reason: {note}", $"/BorrowRequests/Details/{id}", ct);
        return WorkflowResult.Done($"Cancelled {request.ReferenceNo}. {borrower} was told why, and the items are free again.", id);
    }

    public async Task<WorkflowResult> PickUpAsync(int id, string? code, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);

        var nowUtc = NowUtc;
        if (!BorrowWorkflowRules.CanPickUp(request.Status, request.BorrowDate, Today, request.DueAtUtc, nowUtc))
            return WorkflowResult.Fail(request.Status != BorrowRequestStatus.Approved
                ? "Only an approved request can be picked up."
                : $"The pick-up time for this request has passed (it was for {request.BorrowDate.ToString("MMM dd", CultureInfo.InvariantCulture)}, until {ReturnLabel}).");
        if (!ReturnCheckRules.CodeMatches(request.PickUpCode, code))
            return new(false, string.IsNullOrWhiteSpace(code)
                    ? "Enter the student's pick-up code first."
                    : "That pick-up code doesn't match. Ask the student to open the request in LabTrack and read the code again.",
                Errors: [new("code", "Wrong pick-up code.")]);

        var lines = await LinesAsync(id, ct);
        foreach (var (e, qty) in lines)
            if (e.AvailableQuantity < qty)
                return WorkflowResult.Fail($"Only {e.AvailableQuantity} {e.Name} on the shelf ({qty} needed). Check the stock in Equipment.");

        foreach (var (e, qty) in lines)
        {
            e.AvailableQuantity -= qty;
            e.UpdatedAt = nowUtc;
        }
        request.Status = BorrowRequestStatus.Borrowed;
        request.ReleasedAt = nowUtc;
        request.UpdatedAt = nowUtc;

        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Equipment.Name, l.Quantity)).ToList());
        Tell(request, NotificationType.ReturnDeadline, $"Return by {ReturnLabel} today",
            $"You picked up {items}. Please return everything before {ReturnLabel} today ({request.ReferenceNo}).");
        await _db.SaveChangesAsync(ct);
        return WorkflowResult.Done($"{request.ReferenceNo} picked up. It is due back by {ReturnLabel}.", id);
    }

    public Task<WorkflowResult> ReturnAsync(int id, UserScope scope, CancellationToken ct = default) =>
        RecordReturnAsync(id, new ReturnForm { AllBack = true }, scope, ct);

    public async Task<WorkflowResult> RecordReturnAsync(int id, ReturnForm form, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);
        if (!BorrowWorkflowRules.CanReturn(request.Status)) return WorkflowResult.Fail("Only borrowed items can be returned.");

        // What is still out, and what the lab says came back now
        var rows = await _db.BorrowRequestItems.Where(i => i.BorrowRequestId == id).OrderBy(i => i.Id).ToListAsync(ct);
        var equipmentIds = rows.Select(i => i.EquipmentId).ToList();
        var equipment = await _db.Equipment.Where(e => equipmentIds.Contains(e.Id)).ToListAsync(ct);
        var lines = rows.Select(i =>
        {
            var name = equipment.First(e => e.Id == i.EquipmentId).Name;
            var outstanding = ReturnCheckRules.Outstanding(i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity);
            return form.AllBack
                ? new ReturnLine(i.Id, name, outstanding, outstanding, 0, 0)
                : new ReturnLine(i.Id, name, outstanding, form.GoodOf(i.Id), form.DamagedOf(i.Id), form.MissingOf(i.Id));
        }).ToList();

        var errors = ReturnCheckRules.Validate(lines, form.Note);
        if (errors.Count > 0) return new(false, errors[0].Message, Errors: errors);

        // Stock: fine units back on the shelf, damaged ones set aside, missing ones off the total
        var nowUtc = NowUtc;
        foreach (var line in lines.Where(l => l.Total > 0))
        {
            var row = rows.First(i => i.Id == line.ItemId);
            row.ReturnedQuantity += line.Good;
            row.DamagedQuantity += line.Damaged;
            row.MissingQuantity += line.Missing;

            var e = equipment.First(x => x.Id == row.EquipmentId);
            e.TotalQuantity = Math.Max(0, e.TotalQuantity - line.Missing);
            e.InRepairQuantity += line.Damaged;
            e.AvailableQuantity = Math.Min(Math.Max(0, e.TotalQuantity - e.InRepairQuantity), e.AvailableQuantity + line.Good);
            e.UpdatedAt = nowUtc;
        }

        var complete = ReturnCheckRules.Completes(lines);
        var note = AccountRules.Tidy(form.Note);
        var summary = ReturnCheckRules.Describe(lines);
        _db.ReturnRecords.Add(new ReturnRecord
        {
            BorrowRequestId = id,
            RecordedAt = nowUtc,
            RecordedById = scope.UserId,
            GoodUnits = lines.Sum(l => l.Good),
            DamagedUnits = lines.Sum(l => l.Damaged),
            MissingUnits = lines.Sum(l => l.Missing),
            Summary = AlertText.Fit(summary, 500),
            Note = string.IsNullOrEmpty(note) ? null : note
        });
        request.UpdatedAt = nowUtc;

        var (labName, _, _) = await LabAsync(request.LaboratoryId, ct);
        var late = nowUtc > request.DueAtUtc;
        var lateText = late ? $"{BorrowTimeline.LateBy(nowUtc - request.DueAtUtc)} late" : "on time";
        var problems = lines.Any(l => l.Damaged > 0 || l.Missing > 0);
        string message;
        if (complete)
        {
            request.Status = BorrowRequestStatus.Returned;
            request.ReturnedAt = nowUtc;
            Tell(request, NotificationType.RequestUpdate, problems ? "Return recorded, with a problem" : "Items returned",
                problems
                    ? $"{labName} recorded {request.ReferenceNo}: {summary}. Note: {note}"
                    : $"{labName} recorded the return of {ReturnRules.DescribeItems(lines.Where(l => l.Good > 0).Select(l => (l.Name, l.Good)).ToList())} ({request.ReferenceNo}), {lateText}. Thank you!");
            message = $"{request.ReferenceNo} returned, {lateText}.{(problems ? " Damaged units are set aside for repair; missing ones were taken off the total." : "")}";
        }
        else
        {
            var stillOut = ReturnCheckRules.StillOut(lines);
            Tell(request, NotificationType.RequestUpdate, "Part of your items returned",
                $"{labName} recorded {request.ReferenceNo}: {summary}.{(problems ? $" Note: {note}" : "")} Still out: {stillOut}. " +
                (late ? "Please return it now." : $"Please return it by {ReturnLabel}."));
            message = $"Recorded. Still out: {stillOut}.";
        }
        await _db.SaveChangesAsync(ct);

        if (problems)
        {
            var borrower = await NameAsync(request.BorrowerId, ct);
            await _alerts.NotifyAsync(NotificationType.EquipmentChange, $"{request.ReferenceNo}: items came back damaged or missing",
                who => $"{who} recorded {summary} from {borrower} at {labName}. Note: {note}", $"/BorrowRequests/Details/{id}", ct);
        }
        return WorkflowResult.Done(message, id);
    }

    // ======================================================================== dashboard

    public async Task<IReadOnlyList<PickUpCard>> ReadyToPickUpAsync(string studentId, CancellationToken ct = default)
    {
        var today = Today;
        var nowUtc = NowUtc;
        var rows = await _db.BorrowRequests
            .Where(r => r.BorrowerId == studentId && r.Status == BorrowRequestStatus.Approved && r.BorrowDate == today && r.DueAtUtc > nowUtc)
            .OrderBy(r => r.DecidedAt)
            .Select(r => new
            {
                r.Id, Lab = r.Laboratory!.Name, r.Laboratory.Location,
                Org = r.Laboratory.Organization == null ? null : r.Laboratory.Organization.DisplayName,
                r.DecidedAt, r.UpdatedAt, r.DueAtUtc, r.PickUpCode,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new { i.Equipment!.Name, i.Quantity }).ToList()
            })
            .ToListAsync(ct);
        return rows.Select(r => new PickUpCard(r.Id, r.Lab, r.Location, r.Org ?? "the Admin",
                r.Items.Select(i => (i.Name, i.Quantity)).ToList(), LocalTime.FromUtc(r.DecidedAt ?? r.UpdatedAt), r.DueAtUtc, r.PickUpCode))
            .ToList();
    }

    // ======================================================================== lab: Today, live refresh

    private IQueryable<Laboratory> ManagedLabs(UserScope scope) =>
        scope.IsAdmin
            ? _db.Laboratories.Where(l => l.OrganizationId == null)
            : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId);

    /// <summary>Requests of the labs this user handles (one lab when chosen).</summary>
    private async Task<(List<LabOption> Labs, IQueryable<BorrowRequest> Requests, int? LabId)> ManagedRequestsAsync(
        UserScope scope, int? labId, CancellationToken ct)
    {
        var labs = (await ManagedLabs(scope).OrderBy(l => l.Name).Select(l => new { l.Id, l.Name }).ToListAsync(ct))
            .Select(l => new LabOption(l.Id, l.Name)).ToList();
        var chosen = labId is int id && labs.Any(l => l.Id == id) ? labId : null;
        var ids = chosen is int one ? [one] : labs.Select(l => l.Id).ToList();
        return (labs, _db.BorrowRequests.Where(r => ids.Contains(r.LaboratoryId)), chosen);
    }

    public async Task<LabTodayViewModel> GetTodayAsync(UserScope scope, int? labId, CancellationToken ct = default)
    {
        var nowUtc = NowUtc;
        var today = Today;
        var todayStartUtc = LocalTime.ToUtc(today.ToDateTime(TimeOnly.MinValue));
        var (labs, requests, chosen) = await ManagedRequestsAsync(scope, labId, ct);

        var pending = BorrowRequestStatus.Pending;
        var approved = BorrowRequestStatus.Approved;
        var borrowed = BorrowRequestStatus.Borrowed;
        var rows = await requests
            .Where(r => (r.Status == pending && r.BorrowDate == today && r.DueAtUtc > nowUtc)
                     || (r.Status == approved && r.BorrowDate == today && r.DueAtUtc > nowUtc)
                     || r.Status == borrowed)
            .OrderBy(r => r.DueAtUtc).ThenBy(r => r.RequestedAt)
            .Select(r => new
            {
                r.Id, r.Status, r.Purpose, r.RequestedAt, r.DecidedAt, r.DueAtUtc, r.PickUpCode,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                Code = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
                Lab = r.Laboratory!.Name,
                Items = r.Items.OrderBy(i => i.Id)
                    .Select(i => new { i.Equipment!.Name, i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity }).ToList()
            })
            .ToListAsync(ct);

        // Problems the borrowers reported on items that are still out
        var outIds = rows.Where(r => r.Status == borrowed).Select(r => r.Id).ToList();
        var problemCounts = outIds.Count == 0
            ? new Dictionary<int, int>()
            : (await _db.ProblemReports.Where(p => outIds.Contains(p.BorrowRequestId)).Select(p => p.BorrowRequestId).ToListAsync(ct))
                .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());

        var cards = rows.Select(r =>
        {
            var lines = r.Status == borrowed
                ? r.Items.Select(i => (i.Name, Quantity: ReturnCheckRules.Outstanding(i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity)))
                         .Where(i => i.Quantity > 0).ToList()
                : r.Items.Select(i => (i.Name, i.Quantity)).ToList();
            var partly = r.Status == borrowed && r.Items.Any(i => i.ReturnedQuantity + i.DamagedQuantity + i.MissingQuantity > 0);
            return (r.Status, Card: new TodayCard(r.Id, r.Borrower, r.Code, r.Lab, ReturnRules.DescribeItems(lines), lines.Sum(l => l.Quantity),
                r.Purpose, r.RequestedAt, r.DecidedAt, r.DueAtUtc, !string.IsNullOrEmpty(r.PickUpCode), partly,
                problemCounts.GetValueOrDefault(r.Id)));
        }).ToList();

        return new LabTodayViewModel
        {
            Labs = labs,
            LabId = chosen,
            ToApprove = cards.Where(c => c.Status == pending).Select(c => c.Card).OrderBy(c => c.RequestedAtUtc).ToList(),
            ToHandOut = cards.Where(c => c.Status == approved).Select(c => c.Card).OrderBy(c => c.ApprovedAtUtc).ToList(),
            OutNow = cards.Where(c => c.Status == borrowed && c.Card.DueAtUtc >= nowUtc).Select(c => c.Card).ToList(),
            Overdue = cards.Where(c => c.Status == borrowed && c.Card.DueAtUtc < nowUtc).Select(c => c.Card).ToList(),
            ReturnedToday = await requests.CountAsync(r => r.Status == BorrowRequestStatus.Returned && r.ReturnedAt >= todayStartUtc, ct),
            ClosedToday = (await _calendar.ClosedReasonsAsync(labs.Where(l => chosen is null || l.Id == chosen).Select(l => l.Id).ToList(), today, ct))
                .Select(c => (labs.First(l => l.Id == c.Key).Name, c.Value)).ToList(),
            NowUtc = nowUtc,
            NowLocal = LocalTime.FromUtc(nowUtc),
            ReturnTimeLabel = ReturnLabel,
            RequestsOpen = BorrowWorkflowRules.IsOpen(LocalTime.FromUtc(nowUtc), _options.ReturnTimeOfDay),
            LiveStamp = await LabStampAsync(scope, chosen, ct)
        };
    }

    public async Task<string> StudentStampAsync(string studentId, CancellationToken ct = default)
    {
        var mine = _db.BorrowRequests.Where(r => r.BorrowerId == studentId);
        var lastChange = await mine.OrderByDescending(r => r.UpdatedAt).Select(r => (DateTime?)r.UpdatedAt).FirstOrDefaultAsync(ct);
        var count = await mine.CountAsync(ct);
        var nowUtc = NowUtc;
        var overdue = await mine.CountAsync(r => r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc < nowUtc, ct);
        var lastNote = await _db.Notifications.Where(n => n.UserId == studentId)
            .OrderByDescending(n => n.Id).Select(n => n.Id).FirstOrDefaultAsync(ct);
        return Stamp(lastChange, count, overdue, lastNote);
    }

    public async Task<string> LabStampAsync(UserScope scope, int? labId, CancellationToken ct = default)
    {
        var (_, requests, _) = await ManagedRequestsAsync(scope, labId, ct);
        var lastChange = await requests.OrderByDescending(r => r.UpdatedAt).Select(r => (DateTime?)r.UpdatedAt).FirstOrDefaultAsync(ct);
        var count = await requests.CountAsync(ct);
        var nowUtc = NowUtc;
        var overdue = await requests.CountAsync(r => r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc < nowUtc, ct);
        return Stamp(lastChange, count, overdue, 0);
    }

    private static string Stamp(DateTime? lastChange, int count, int overdue, int lastNote) =>
        string.Create(CultureInfo.InvariantCulture, $"{lastChange?.Ticks ?? 0:x}-{count}-{overdue}-{lastNote}");

    // ======================================================================== helpers

    private async Task<string> NameAsync(string userId, CancellationToken ct) =>
        await _db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName != "" ? u.DisplayName : u.Email).FirstOrDefaultAsync(ct) ?? "A student";

    private async Task<(string Name, string? Location, string? OrganizationId)> LabAsync(int labId, CancellationToken ct)
    {
        var lab = await _db.Laboratories.Where(l => l.Id == labId).Select(l => new { l.Name, l.Location, l.OrganizationId }).FirstOrDefaultAsync(ct);
        return lab is null ? ("the laboratory", null, null) : (lab.Name, lab.Location, lab.OrganizationId);
    }

    private async Task<string> ItemsTextAsync(int requestId, CancellationToken ct)
    {
        var lines = await _db.BorrowRequestItems.Where(i => i.BorrowRequestId == requestId).OrderBy(i => i.Id)
            .Select(i => new { i.Equipment!.Name, i.Quantity }).ToListAsync(ct);
        return ReturnRules.DescribeItems(lines.Select(l => (l.Name, l.Quantity)).ToList());
    }

    /// <summary>A notification for the borrower about their request (saved with the request).</summary>
    private Notification Tell(BorrowRequest request, NotificationType type, string title, string message)
    {
        var note = new Notification
        {
            UserId = request.BorrowerId,
            Type = type,
            Title = title,
            Message = AlertText.Fit(message, 500),
            BorrowRequestId = request.Id,
            CreatedAt = NowUtc
        };
        _db.Notifications.Add(note);
        return note;
    }

    /// <summary>Tells whoever handles the laboratory: its organization, or every Admin when it has none.</summary>
    private async Task TellLabAsync(int requestId, int labId, string title, string message, CancellationToken ct,
        NotificationType type = NotificationType.NewRequest)
    {
        try
        {
            var (_, _, orgId) = await LabAsync(labId, ct);
            if (orgId is null)
            {
                await _alerts.NotifyAsync(type, title, _ => message, $"/BorrowRequests/Details/{requestId}", ct);
                return;
            }
            _db.Notifications.Add(new Notification
            {
                UserId = orgId,
                Type = type,
                Title = AlertText.Fit(title, 120),
                Message = AlertText.Fit(message, 500),
                BorrowRequestId = requestId,
                CreatedAt = NowUtc
            });
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The request itself is saved; a missing notification must not turn it into an error page.
            _logger.LogWarning(ex, "Could not tell the laboratory about request {Id}.", requestId);
        }
    }
}
