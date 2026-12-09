using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Admin;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Borrowing;
using LabTrack.ViewModels.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Borrowing;

/// <summary>Lists and details of borrow requests (Admin: all labs; Organization: its own labs). Changes go through <see cref="BorrowingWorkflow"/>.</summary>
public interface IBorrowRequestService
{
    Task<BorrowRequestIndexViewModel> GetIndexAsync(BorrowRequestQuery query, UserScope scope, CancellationToken ct = default);
    Task<BorrowRequestDetailsViewModel?> GetDetailsAsync(int id, UserScope scope, CancellationToken ct = default);

    /// <summary>Student portal: a request of this borrower only (null for anyone else's).</summary>
    Task<BorrowRequestDetailsViewModel?> GetDetailsForBorrowerAsync(int id, string borrowerId, CancellationToken ct = default);
    Task<byte[]> ExportCsvAsync(BorrowRequestQuery query, UserScope scope, CancellationToken ct = default);
}

public class BorrowRequestService : IBorrowRequestService
{
    public const int PageSize = 10;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;

    public BorrowRequestService(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
    }

    private IQueryable<BorrowRequest> RequestsFor(UserScope scope) =>
        scope.IsAdmin ? _db.BorrowRequests : _db.BorrowRequests.Where(r => r.Laboratory!.OrganizationId == scope.UserId);

    // ---------------------------------------------------------------- filters

    private static IQueryable<BorrowRequest> ApplyTab(IQueryable<BorrowRequest> q, BorrowTab tab, DateTime nowUtc) => tab switch
    {
        BorrowTab.Pending => q.Where(r => r.Status == BorrowRequestStatus.Pending),
        BorrowTab.Approved => q.Where(r => r.Status == BorrowRequestStatus.Approved),
        BorrowTab.Borrowed => q.Where(r => r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc >= nowUtc),
        BorrowTab.Overdue => q.Where(r => r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc < nowUtc),
        BorrowTab.Returned => q.Where(r => r.Status == BorrowRequestStatus.Returned),
        BorrowTab.Rejected => q.Where(r => r.Status == BorrowRequestStatus.Rejected),
        BorrowTab.Cancelled => q.Where(r => r.Status == BorrowRequestStatus.Cancelled),
        _ => q
    };

    private static IQueryable<BorrowRequest> ApplyFilters(IQueryable<BorrowRequest> q, BorrowRequestQuery query)
    {
        q = BorrowSearch.Apply(q, query.Search);
        if (query.LaboratoryId.HasValue)
            q = q.Where(r => r.LaboratoryId == query.LaboratoryId.Value);
        if (query.BorrowerType.HasValue)
            q = q.Where(r => r.BorrowerType == query.BorrowerType.Value);
        if (query.Date.HasValue)
            q = q.Where(r => r.BorrowDate == query.Date.Value);
        return q;
    }

    private static IQueryable<BorrowRequest> ApplySort(IQueryable<BorrowRequest> q, BorrowSort sort) => sort switch
    {
        BorrowSort.Oldest => q.OrderBy(r => r.RequestedAt).ThenBy(r => r.Id),
        BorrowSort.BorrowDate => q.OrderByDescending(r => r.BorrowDate).ThenByDescending(r => r.RequestedAt),
        _ => q.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
    };

    private static readonly Expression<Func<BorrowRequest, BorrowRequestRow>> ToRow = r => new BorrowRequestRow
    {
        Id = r.Id,
        BorrowerName = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
        BorrowerCode = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
        BorrowerType = r.BorrowerType,
        LaboratoryName = r.Laboratory!.Name,
        FirstItemName = r.Items.OrderBy(i => i.Id).Select(i => i.Equipment!.Name).FirstOrDefault(),
        ItemCount = r.Items.Count(),
        TotalUnits = r.Items.Sum(i => i.Quantity),
        BorrowDate = r.BorrowDate,
        DueAtUtc = r.DueAtUtc,
        SavedStatus = r.Status,
        RequestedAt = r.RequestedAt,
        ReminderSentAt = r.ReminderSentAt
    };

    // ---------------------------------------------------------------- list

    public async Task<BorrowRequestIndexViewModel> GetIndexAsync(BorrowRequestQuery query, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var todayStartUtc = LocalTime.ToUtc(nowLocal.Date);
        var todayEndUtc = LocalTime.ToUtc(nowLocal.Date.AddDays(1));

        var mine = RequestsFor(scope);
        var borrowed = mine.Where(r => r.Status == BorrowRequestStatus.Borrowed);

        var stats = new BorrowRequestStats
        {
            Pending = await mine.CountAsync(r => r.Status == BorrowRequestStatus.Pending, ct),
            OutNow = await borrowed.CountAsync(ct),
            UnitsOut = await borrowed.SelectMany(r => r.Items).SumAsync(i => i.Quantity - i.ReturnedQuantity - i.DamagedQuantity - i.MissingQuantity, ct),
            Overdue = await borrowed.CountAsync(r => r.DueAtUtc < nowUtc, ct),
            DueTonight = await borrowed.CountAsync(r => r.DueAtUtc >= nowUtc && r.DueAtUtc < todayEndUtc, ct),
            ReturnedToday = await mine.CountAsync(r => r.Status == BorrowRequestStatus.Returned && r.ReturnedAt >= todayStartUtc, ct)
        };

        // Tab counts follow the search/filters, but not the selected tab.
        var filtered = ApplyFilters(mine, query);
        var tabCounts = new Dictionary<BorrowTab, int>();
        foreach (var tab in Enum.GetValues<BorrowTab>())
            tabCounts[tab] = await ApplyTab(filtered, tab, nowUtc).CountAsync(ct);

        var list = ApplyTab(filtered, query.Status, nowUtc);
        var total = tabCounts[query.Status];
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var page = Math.Clamp(query.Page, 1, totalPages);
        query.Page = page;

        var rows = await ApplySort(list, query.Sort)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(ToRow)
            .ToListAsync(ct);
        foreach (var row in rows)
            row.Status = BorrowRules.DisplayStatus(row.SavedStatus, row.DueAtUtc, nowUtc);

        var labs = await (scope.IsAdmin ? _db.Laboratories : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId))
            .OrderBy(l => l.Name).Select(l => new { l.Id, l.Name, l.Code }).ToListAsync(ct);

        return new BorrowRequestIndexViewModel
        {
            Query = query,
            Stats = stats,
            TabCounts = tabCounts,
            Items = new PagedResult<BorrowRequestRow> { Items = rows, Page = page, PageSize = PageSize, TotalCount = total },
            Laboratories = labs.Select(l => new SelectOption(l.Id.ToString(CultureInfo.InvariantCulture), $"{l.Name} ({l.Code})")).ToList(),
            IsAdmin = scope.IsAdmin,
            ReturnTimeLabel = BorrowRules.FormatTime(_options.ReturnTimeOfDay),
            NowLocal = nowLocal
        };
    }

    // ---------------------------------------------------------------- details

    public async Task<BorrowRequestDetailsViewModel?> GetDetailsAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var details = await DetailsAsync(RequestsFor(scope), id, ct);
        if (details is not null)
            details.CanManage = BorrowWorkflowRules.CanManage(details.LaboratoryOrganizationId, scope.UserId, scope.IsAdmin);
        return details;
    }

    public Task<BorrowRequestDetailsViewModel?> GetDetailsForBorrowerAsync(int id, string borrowerId, CancellationToken ct = default) =>
        DetailsAsync(_db.BorrowRequests.Where(r => r.BorrowerId == borrowerId), id, ct);

    private async Task<BorrowRequestDetailsViewModel?> DetailsAsync(IQueryable<BorrowRequest> source, int id, CancellationToken ct)
    {
        var details = await source
            .Where(r => r.Id == id)
            .Select(r => new BorrowRequestDetailsViewModel
            {
                Id = r.Id,
                BorrowerName = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                BorrowerEmail = r.Borrower.Email,
                BorrowerCode = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
                BorrowerPhone = r.Borrower.PhoneNumber,
                BorrowerCourse = r.Borrower.Course,
                BorrowerType = r.BorrowerType,
                LaboratoryId = r.LaboratoryId,
                LaboratoryName = r.Laboratory!.Name,
                LaboratoryCode = r.Laboratory.Code,
                LaboratoryLocation = r.Laboratory.Location,
                LaboratoryOrganizationId = r.Laboratory.OrganizationId,
                OrganizationName = r.Laboratory.Organization == null
                    ? null
                    : (r.Laboratory.Organization.DisplayName != "" ? r.Laboratory.Organization.DisplayName : r.Laboratory.Organization.Email),
                Purpose = r.Purpose,
                BorrowDate = r.BorrowDate,
                DueAtUtc = r.DueAtUtc,
                SavedStatus = r.Status,
                RequestedAt = r.RequestedAt,
                DecidedAt = r.DecidedAt,
                DecidedByName = r.DecidedBy == null
                    ? null
                    : (r.DecidedBy.DisplayName != "" ? r.DecidedBy.DisplayName : r.DecidedBy.Email),
                DecisionNote = r.DecisionNote,
                ReleasedAt = r.ReleasedAt,
                ReturnedAt = r.ReturnedAt,
                CancelledAt = r.CancelledAt,
                ReminderSentAt = r.ReminderSentAt,
                OverdueNoticeSentAt = r.OverdueNoticeSentAt,
                PickUpCode = r.PickUpCode,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new BorrowRequestLine
                {
                    ItemId = i.Id,
                    EquipmentId = i.EquipmentId,
                    Name = i.Equipment!.Name,
                    Brand = i.Equipment.Brand,
                    Model = i.Equipment.Model,
                    CategoryName = i.Equipment.Category!.Name,
                    PhotoPath = i.Equipment.PhotoPath,
                    Quantity = i.Quantity,
                    ReturnedQuantity = i.ReturnedQuantity,
                    DamagedQuantity = i.DamagedQuantity,
                    MissingQuantity = i.MissingQuantity
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (details is null) return null;

        // What came back: old requests (before return checks) count as complete and fine
        foreach (var line in details.Items)
        {
            (line.ReturnedQuantity, line.DamagedQuantity, line.MissingQuantity) = ReturnCheckRules.Outcome(
                details.SavedStatus, line.Quantity, line.ReturnedQuantity, line.DamagedQuantity, line.MissingQuantity);
            line.Outstanding = details.SavedStatus == BorrowRequestStatus.Borrowed
                ? ReturnCheckRules.Outstanding(line.Quantity, line.ReturnedQuantity, line.DamagedQuantity, line.MissingQuantity)
                : 0;
        }
        details.Problems = (await _db.ProblemReports
                .Where(x => x.BorrowRequestId == id)
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
                .Select(x => new { x.CreatedAt, Item = x.Equipment == null ? null : x.Equipment.Name, x.Message })
                .ToListAsync(ct))
            .Select(x => new ProblemView(x.CreatedAt, x.Item, x.Message))
            .ToList();
        details.Returns = (await _db.ReturnRecords
                .Where(x => x.BorrowRequestId == id)
                .OrderBy(x => x.RecordedAt).ThenBy(x => x.Id)
                .Select(x => new
                {
                    x.RecordedAt, x.GoodUnits, x.DamagedUnits, x.MissingUnits, x.Summary, x.Note,
                    By = x.RecordedBy == null ? null : (x.RecordedBy.DisplayName != "" ? x.RecordedBy.DisplayName : x.RecordedBy.Email)
                })
                .ToListAsync(ct))
            .Select(x => new ReturnRecordView(x.RecordedAt, x.By, x.GoodUnits, x.DamagedUnits, x.MissingUnits, x.Summary, x.Note))
            .ToList();

        // Overdue reminders sent by hand (the borrower's copies)
        details.FollowUps = (await _db.Notifications
                .Where(n => n.BorrowRequestId == id && n.Type == NotificationType.OverdueFollowUp && n.UserId == n.BorrowRequest!.BorrowerId)
                .OrderBy(n => n.CreatedAt).ThenBy(n => n.Id)
                .Select(n => new { n.CreatedAt, By = n.Sender == null ? null : (n.Sender.DisplayName != "" ? n.Sender.DisplayName : n.Sender.Email) })
                .ToListAsync(ct))
            .Select(n => new FollowUpEntry(n.CreatedAt, n.By))
            .ToList();

        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        (details.FollowUpState, details.FollowUpAvailableAtUtc) = ReturnRules.FollowUp(
            details.SavedStatus, details.DueAtUtc, details.OverdueNoticeSentAt, details.FollowUps.LastOrDefault()?.SentAtUtc, nowUtc);
        details.Status = BorrowRules.DisplayStatus(details.SavedStatus, details.DueAtUtc, nowUtc);
        details.ReturnTimeLabel = BorrowRules.FormatTime(_options.ReturnTimeOfDay);
        details.NowLocal = LocalTime.FromUtc(nowUtc);
        details.Timeline = BorrowTimeline.Build(details, details.ReturnTimeLabel, nowUtc);
        return details;
    }

    // ---------------------------------------------------------------- export

    public async Task<byte[]> ExportCsvAsync(BorrowRequestQuery query, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var requests = await ApplySort(ApplyTab(ApplyFilters(RequestsFor(scope), query), query.Status, nowUtc), query.Sort)
            .Select(r => new
            {
                r.Id,
                r.RequestedAt,
                r.BorrowDate,
                r.DueAtUtc,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                r.BorrowerType,
                Code = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
                Laboratory = r.Laboratory!.Name,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new { i.Equipment!.Name, i.Quantity }).ToList(),
                r.Status,
                r.ReturnedAt,
                r.Purpose
            })
            .ToListAsync(ct);

        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("Reference,Requested,Borrow Date,Return By,Borrower,Type,ID / Charter,Laboratory,Items,Units,Status,Returned,Purpose");
        foreach (var r in requests)
        {
            var cells = new[]
            {
                BorrowRequest.FormatReference(r.Id),
                LocalTime.FromUtc(r.RequestedAt).ToString("yyyy-MM-dd HH:mm", inv),
                r.BorrowDate.ToString("yyyy-MM-dd", inv),
                LocalTime.FromUtc(r.DueAtUtc).ToString("yyyy-MM-dd HH:mm", inv),
                r.Borrower,
                r.BorrowerType.ToString(),
                r.Code ?? "",
                r.Laboratory,
                string.Join("; ", r.Items.Select(i => $"{i.Name} x{i.Quantity}")),
                r.Items.Sum(i => i.Quantity).ToString(inv),
                BorrowRules.DisplayStatus(r.Status, r.DueAtUtc, nowUtc).ToString(),
                r.ReturnedAt is DateTime ret ? LocalTime.FromUtc(ret).ToString("yyyy-MM-dd HH:mm", inv) : "",
                r.Purpose
            };
            sb.AppendLine(string.Join(",", cells.Select(DashboardCsvExporter.Escape)));
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }
}
