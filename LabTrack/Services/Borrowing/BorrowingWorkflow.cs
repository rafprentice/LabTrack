using System.Globalization;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Notifications;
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

    /// <summary>The form filled with one of the student's pending requests (same laboratory). Null = not theirs.</summary>
    Task<RequestCatalogViewModel?> GetEditAsync(string studentId, int id, CancellationToken ct = default);

    /// <summary>A new request filled from a past one: same laboratory, items (up to what's left today) and purpose.</summary>
    Task<RequestCatalogViewModel?> RequestAgainAsync(string studentId, int id, CancellationToken ct = default);

    Task<WorkflowResult> ApproveAsync(int id, UserScope scope, CancellationToken ct = default);
    Task<WorkflowResult> RejectAsync(int id, string? note, UserScope scope, CancellationToken ct = default);
    Task<WorkflowResult> CancelApprovalAsync(int id, string? reason, UserScope scope, CancellationToken ct = default);
    Task<WorkflowResult> PickUpAsync(int id, UserScope scope, CancellationToken ct = default);
    Task<WorkflowResult> ReturnAsync(int id, UserScope scope, CancellationToken ct = default);

    /// <summary>Dashboard: approved requests the student can collect today.</summary>
    Task<IReadOnlyList<PickUpCard>> ReadyToPickUpAsync(string studentId, CancellationToken ct = default);
}

public class BorrowingWorkflow : IBorrowingWorkflow
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;
    private readonly IAdminAlerts _alerts;
    private readonly ILogger<BorrowingWorkflow> _logger;

    public BorrowingWorkflow(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options, IAdminAlerts alerts,
                             ILogger<BorrowingWorkflow> logger)
    {
        _db = db;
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
        return labs.Select(l => new LabChoice(l.Id, l.Name, l.Code, l.Location, l.Org ?? "the Admin", l.Stock.Count,
                l.Stock.Sum(e => BorrowWorkflowRules.Requestable(e.AvailableQuantity, reserved.GetValueOrDefault(e.Id), e.Condition))))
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
        var lab = labs.FirstOrDefault(l => l.Id == (labId ?? form?.LabId)) ?? labs.FirstOrDefault(l => l.Items > 0) ?? labs.FirstOrDefault();
        var items = lab is null ? [] : await ItemsAsync(lab.Id, reserved, ct);
        var block = await BlockAsync(studentId, ct);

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

        var (labName, location, _) = await LabAsync(request.LaboratoryId, ct);
        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Equipment.Name, l.Quantity)).ToList());
        Tell(request, NotificationType.RequestUpdate, "Request approved",
            $"{request.ReferenceNo}: pick up {items} at {labName}{(location is null ? "" : $" ({location})")} today and return everything by {ReturnLabel}.");
        await _db.SaveChangesAsync(ct);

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
        Tell(request, NotificationType.RequestUpdate, "Request not approved",
            $"{request.ReferenceNo} for {items} from {labName} was not approved: {reason}");
        await _db.SaveChangesAsync(ct);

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
        Tell(request, NotificationType.RequestUpdate, "Request cancelled by the lab",
            $"{request.ReferenceNo} for {items} from {labName} was cancelled: {note}");
        await _db.SaveChangesAsync(ct);

        var borrower = await NameAsync(request.BorrowerId, ct);
        await _alerts.NotifyAsync(NotificationType.RequestDecision, $"{request.ReferenceNo} approval cancelled",
            who => $"{who} cancelled the approval of {borrower}'s request for {items} from {labName}. Reason: {note}", $"/BorrowRequests/Details/{id}", ct);
        return WorkflowResult.Done($"Cancelled {request.ReferenceNo}. {borrower} was told why, and the items are free again.", id);
    }

    public async Task<WorkflowResult> PickUpAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);

        var nowUtc = NowUtc;
        if (!BorrowWorkflowRules.CanPickUp(request.Status, request.BorrowDate, Today, request.DueAtUtc, nowUtc))
            return WorkflowResult.Fail(request.Status != BorrowRequestStatus.Approved
                ? "Only an approved request can be picked up."
                : $"The pick-up time for this request has passed (it was for {request.BorrowDate.ToString("MMM dd", CultureInfo.InvariantCulture)}, until {ReturnLabel}).");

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

    public async Task<WorkflowResult> ReturnAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var (request, error, notFound) = await ManagedAsync(id, scope, ct);
        if (notFound) return WorkflowResult.Missing();
        if (request is null) return WorkflowResult.Fail(error!);
        if (!BorrowWorkflowRules.CanReturn(request.Status)) return WorkflowResult.Fail("Only borrowed items can be returned.");

        var nowUtc = NowUtc;
        var lines = await LinesAsync(id, ct);
        foreach (var (e, qty) in lines)
        {
            e.AvailableQuantity = Math.Min(e.TotalQuantity, e.AvailableQuantity + qty);
            e.UpdatedAt = nowUtc;
        }
        request.Status = BorrowRequestStatus.Returned;
        request.ReturnedAt = nowUtc;
        request.UpdatedAt = nowUtc;

        var late = nowUtc > request.DueAtUtc;
        var (labName, _, _) = await LabAsync(request.LaboratoryId, ct);
        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Equipment.Name, l.Quantity)).ToList());
        Tell(request, NotificationType.RequestUpdate, "Items returned",
            $"{labName} recorded the return of {items} ({request.ReferenceNo}){(late ? $", {BorrowTimeline.LateBy(nowUtc - request.DueAtUtc)} late" : ", on time")}. Thank you!");
        await _db.SaveChangesAsync(ct);
        return WorkflowResult.Done(late
            ? $"{request.ReferenceNo} returned, {BorrowTimeline.LateBy(nowUtc - request.DueAtUtc)} late."
            : $"{request.ReferenceNo} returned on time.", id);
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
                r.DecidedAt, r.UpdatedAt, r.DueAtUtc,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new { i.Equipment!.Name, i.Quantity }).ToList()
            })
            .ToListAsync(ct);
        return rows.Select(r => new PickUpCard(r.Id, r.Lab, r.Location, r.Org ?? "the Admin",
                r.Items.Select(i => (i.Name, i.Quantity)).ToList(), LocalTime.FromUtc(r.DecidedAt ?? r.UpdatedAt), r.DueAtUtc))
            .ToList();
    }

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
    private void Tell(BorrowRequest request, NotificationType type, string title, string message) =>
        _db.Notifications.Add(new Notification
        {
            UserId = request.BorrowerId,
            Type = type,
            Title = title,
            Message = AlertText.Fit(message, 500),
            BorrowRequestId = request.Id,
            CreatedAt = NowUtc
        });

    /// <summary>Tells whoever handles the laboratory: its organization, or every Admin when it has none.</summary>
    private async Task TellLabAsync(int requestId, int labId, string title, string message, CancellationToken ct)
    {
        try
        {
            var (_, _, orgId) = await LabAsync(labId, ct);
            if (orgId is null)
            {
                await _alerts.NotifyAsync(NotificationType.NewRequest, title, _ => message, $"/BorrowRequests/Details/{requestId}", ct);
                return;
            }
            _db.Notifications.Add(new Notification
            {
                UserId = orgId,
                Type = NotificationType.NewRequest,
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
