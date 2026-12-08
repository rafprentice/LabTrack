using System.Globalization;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Inventory;
using LabTrack.Validation;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Reports;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Reports;

public sealed record ReportResult(ReportDocument? Document, int? RunId, string? Error, bool NotFound = false)
{
    public static ReportResult Missing() => new(null, null, "That report was not found.", NotFound: true);
    public static ReportResult Invalid(string message) => new(null, null, message);

    /// <summary>"labtrack-borrowing-log-1st-semester-ay-2026-2027.csv"</summary>
    public string FileName(string extension) =>
        $"labtrack-{ReportCatalog.Slug(Document!.Title)}-{ReportCatalog.Slug(Document.PeriodLabel.Split('(')[0])}.{extension}";
}

/// <summary>
/// Reports &amp; Analytics. Admin: every laboratory. Organization: only its own laboratories.
/// Every report is built as a ReportDocument, then saved as CSV or shown as a print page (PDF);
/// each one generated is saved in ReportRuns ("Report History") and can be downloaded again, unchanged.
/// </summary>
public interface IReportService
{
    Task<ReportsPageViewModel> GetPageAsync(ReportsQuery query, UserScope scope, CancellationToken ct = default);

    /// <summary>Builds a report and logs it in the history.</summary>
    Task<ReportResult> GenerateAsync(GenerateReportForm form, UserScope scope, CancellationToken ct = default);

    /// <summary>A report from the history, exactly as it was generated. Opening it is not logged again.</summary>
    Task<ReportResult> OpenAsync(int runId, UserScope scope, CancellationToken ct = default);
}

public class ReportService : IReportService
{
    public const int HistoryPageSize = 8;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;

    public ReportService(ApplicationDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    // ---------------------------------------------------------------- facts (one query per period)

    private sealed record LineFact(int EquipmentId, string Name, string Laboratory, string Category, int Quantity);

    private sealed record RequestFact(
        int Id, int LabId, string Lab, string BorrowerId, string Borrower, BorrowerType Type, string? Code, string? Email, string? Phone,
        DateOnly BorrowDate, BorrowRequestStatus Status, DateTime DueAtUtc, DateTime? ReleasedAt, DateTime? ReturnedAt, string Purpose,
        IReadOnlyList<LineFact> Items, string? DecisionNote = null)
    {
        /// <summary>Approved but nobody picked it up by the return time (saved as Cancelled with a note).</summary>
        public bool Expired => Status == BorrowRequestStatus.Cancelled && BorrowWorkflowRules.WhoCancelled(DecisionNote) == CancelledBy.Expired;

        public bool PickedUp => Status is BorrowRequestStatus.Borrowed or BorrowRequestStatus.Returned;
        public int Units => Items.Sum(i => i.Quantity);
        public bool ReturnedLate => Status == BorrowRequestStatus.Returned && ReturnedAt > DueAtUtc;
    }

    private IQueryable<BorrowRequest> RequestsFor(UserScope scope) =>
        scope.IsAdmin ? _db.BorrowRequests : _db.BorrowRequests.Where(r => r.Laboratory!.OrganizationId == scope.UserId);

    private IQueryable<Laboratory> LabsFor(UserScope scope) =>
        scope.IsAdmin ? _db.Laboratories : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId);

    /// <summary>Requests whose borrow date is in [from, to), with their items.</summary>
    private async Task<List<RequestFact>> FactsAsync(UserScope scope, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var raw = await RequestsFor(scope)
            .Where(r => r.BorrowDate >= from && r.BorrowDate < to)
            .OrderBy(r => r.BorrowDate).ThenBy(r => r.Id)
            .Select(r => new
            {
                r.Id,
                r.LaboratoryId,
                Lab = r.Laboratory!.Name,
                r.BorrowerId,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                r.BorrowerType,
                Code = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
                r.Borrower.Email,
                r.Borrower.PhoneNumber,
                r.BorrowDate,
                r.Status,
                r.DueAtUtc,
                r.ReleasedAt,
                r.ReturnedAt,
                r.Purpose,
                r.DecisionNote,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new
                {
                    i.EquipmentId,
                    i.Equipment!.Name,
                    Lab = i.Equipment.Laboratory!.Name,
                    Category = i.Equipment.Category!.Name,
                    i.Quantity
                }).ToList()
            })
            .ToListAsync(ct);

        return raw.Select(r => new RequestFact(r.Id, r.LaboratoryId, r.Lab, r.BorrowerId, r.Borrower, r.BorrowerType, r.Code, r.Email, r.PhoneNumber,
                r.BorrowDate, r.Status, r.DueAtUtc, r.ReleasedAt, r.ReturnedAt, r.Purpose,
                r.Items.Select(i => new LineFact(i.EquipmentId, i.Name, i.Lab, i.Category, i.Quantity)).ToList(), r.DecisionNote))
            .ToList();
    }

    /// <summary>Status shown in reports: like everywhere else, plus "Expired" for approvals nobody picked up.</summary>
    private static BorrowStatus ReportStatus(RequestFact f, DateTime nowUtc) =>
        f.Expired ? BorrowStatus.Expired : BorrowRules.DisplayStatus(f.Status, f.DueAtUtc, nowUtc);

    private sealed record EquipmentStat(int EquipmentId, string Name, string Laboratory, string Category, int Units, int Times, int Borrowers, DateOnly LastBorrowed);

    /// <summary>Units lent per item (picked-up requests only), most first.</summary>
    private static List<EquipmentStat> EquipmentStats(IEnumerable<RequestFact> facts) =>
        facts.Where(f => f.PickedUp)
            .SelectMany(f => f.Items.Select(i => (Fact: f, Item: i)))
            .GroupBy(x => x.Item.EquipmentId)
            .Select(g => new EquipmentStat(g.Key, g.First().Item.Name, g.First().Item.Laboratory, g.First().Item.Category,
                g.Sum(x => x.Item.Quantity), g.Select(x => x.Fact.Id).Distinct().Count(),
                g.Select(x => x.Fact.BorrowerId).Distinct().Count(), g.Max(x => x.Fact.BorrowDate)))
            .OrderByDescending(s => s.Units).ThenByDescending(s => s.Times).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static int? Percent(int part, int whole) =>
        whole <= 0 ? null : (int)Math.Round(part * 100.0 / whole, MidpointRounding.AwayFromZero);

    /// <summary>
    /// "All laboratories" for the Admin. For an organization: "Your laboratories: ..." on its own page,
    /// and "Chess Club's laboratories: ..." on a report (which others may read or download again).
    /// </summary>
    private async Task<string> ScopeLabelAsync(UserScope scope, bool forDocument, CancellationToken ct)
    {
        if (scope.IsAdmin) return "All laboratories";
        var labs = await LabsFor(scope).OrderBy(l => l.Name).Select(l => l.Name).ToListAsync(ct);
        var whose = forDocument ? $"{await NameOfAsync(scope.UserId, ct)}'s laboratories" : "Your laboratories";
        return labs.Count == 0 ? $"{whose} (none assigned yet)" : $"{whose}: {string.Join(", ", labs)}";
    }

    private async Task<string> NameOfAsync(string? userId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(userId)) return "A removed account";
        var name = await _db.Users.Where(u => u.Id == userId)
            .Select(u => u.DisplayName != "" ? u.DisplayName : u.Email).FirstOrDefaultAsync(ct);
        return name ?? "A removed account";
    }

    // ---------------------------------------------------------------- page

    public async Task<ReportsPageViewModel> GetPageAsync(ReportsQuery query, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);
        var currentAy = AcademicCalendar.AcademicYearOf(today);

        var first = await RequestsFor(scope).OrderBy(r => r.BorrowDate).Select(r => (DateOnly?)r.BorrowDate).FirstOrDefaultAsync(ct);
        var firstAy = first is DateOnly f ? Math.Min(AcademicCalendar.AcademicYearOf(f), currentAy) : currentAy;
        var years = Enumerable.Range(firstAy, currentAy - firstAy + 1).Reverse().ToList();

        var ay = query.Ay is int y && years.Contains(y) ? y : currentAy;
        var term = Enum.IsDefined(query.Term) ? query.Term : AcademicTerm.WholeYear;
        query.Ay = ay;
        query.Term = term;

        var (from, to) = AcademicCalendar.Range(ay, term);
        var facts = await FactsAsync(scope, from, to, ct);
        var (pastAy, pastTerm) = AcademicCalendar.Previous(ay, term);
        var (pastFrom, pastTo) = AcademicCalendar.Range(pastAy, pastTerm);
        var pastDates = await RequestsFor(scope).Where(r => r.BorrowDate >= pastFrom && r.BorrowDate < pastTo)
            .Select(r => r.BorrowDate).ToListAsync(ct);

        var kpis = Kpis(facts, pastDates.Count, nowUtc);

        var months = AcademicCalendar.Months(ay, term)
            .Select(m => new MonthBar(m,
                facts.Count(x => x.BorrowDate.Year == m.Year && x.BorrowDate.Month == m.Month),
                pastDates.Count(d => d.Year == m.Year - 1 && d.Month == m.Month)))
            .ToList();

        var statusOrder = new[] { BorrowStatus.Pending, BorrowStatus.Approved, BorrowStatus.Borrowed, BorrowStatus.Overdue, BorrowStatus.Returned, BorrowStatus.Rejected, BorrowStatus.Cancelled, BorrowStatus.Expired };
        var statuses = statusOrder
            .Select(s => new StatusCount(s, facts.Count(x => ReportStatus(x, nowUtc) == s)))
            .ToList();

        var stats = EquipmentStats(facts);
        var top = stats.Take(5).ToList();
        var topMax = top.Count == 0 ? 0 : top[0].Units;
        var topItems = top.Select((s, i) => new TopItem(i + 1, s.Name, s.Laboratory, s.Units, s.Times, Percent(s.Units, topMax) ?? 0)).ToList();

        var labs = await LabsFor(scope).OrderBy(l => l.Name)
            .Select(l => new
            {
                l.Id,
                l.Name,
                l.Code,
                Org = l.Organization == null ? null : (l.Organization.DisplayName != "" ? l.Organization.DisplayName : l.Organization.Email)
            })
            .ToListAsync(ct);
        var labRows = labs.Select(l =>
        {
            var mine = facts.Where(x => x.LabId == l.Id).ToList();
            var returned = mine.Count(x => x.Status == BorrowRequestStatus.Returned);
            return new
            {
                l.Id, l.Name, l.Code, l.Org,
                Requests = mine.Count,
                Units = mine.Where(x => x.PickedUp).Sum(x => x.Units),
                OnTime = Percent(returned - mine.Count(x => x.ReturnedLate), returned),
                Overdue = mine.Count(x => BorrowRules.IsOverdue(x.Status, x.DueAtUtc, nowUtc))
            };
        }).ToList();
        var maxLab = labRows.Count == 0 ? 0 : labRows.Max(l => l.Requests);

        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var monthOptions = AcademicCalendar.Months(ay, term).Where(m => m <= currentMonth)
            .Select(m => new MonthOption(m.ToString("yyyy-MM", Inv), AcademicCalendar.MonthLabel(m))).ToList();

        return new ReportsPageViewModel
        {
            Query = query,
            AcademicYear = ay,
            Term = term,
            PeriodLabel = AcademicCalendar.Label(ay, term),
            PastPeriodLabel = AcademicCalendar.Label(pastAy, pastTerm),
            AvailableYears = years,
            IsAdmin = scope.IsAdmin,
            ScopeLabel = await ScopeLabelAsync(scope, forDocument: false, ct),
            NowLocal = nowLocal,
            Kpis = kpis,
            Months = months,
            Statuses = statuses,
            TopItems = topItems,
            Labs = labRows.Select(l => new LabActivity(l.Id, l.Name, l.Code, l.Org, l.Requests, l.Units, l.OnTime, l.Overdue, Percent(l.Requests, maxLab) ?? 0)).ToList(),
            MonthOptions = monthOptions,
            DefaultMonth = monthOptions.Select(m => m.Value).LastOrDefault(),
            History = await HistoryAsync(scope, query.Page, ct)
        };
    }

    private static ReportKpis Kpis(List<RequestFact> facts, int previousRequests, DateTime nowUtc)
    {
        var picked = facts.Where(x => x.PickedUp).ToList();
        var returned = facts.Count(x => x.Status == BorrowRequestStatus.Returned);
        var onTime = returned - facts.Count(x => x.ReturnedLate);
        var borrowers = facts.GroupBy(x => x.BorrowerId).Select(g => g.First().Type).ToList();
        return new ReportKpis
        {
            Requests = facts.Count,
            PreviousRequests = previousRequests,
            RequestsChangePercent = AcademicCalendar.ChangePercent(previousRequests, facts.Count),
            PickedUp = picked.Count,
            UnitsLent = picked.Sum(x => x.Units),
            Returned = returned,
            ReturnedOnTime = onTime,
            OnTimePercent = Percent(onTime, returned),
            Borrowers = borrowers.Count,
            StudentBorrowers = borrowers.Count(t => t == BorrowerType.Student),
            OrganizationBorrowers = borrowers.Count(t => t == BorrowerType.Organization),
            OverdueNow = facts.Count(x => BorrowRules.IsOverdue(x.Status, x.DueAtUtc, nowUtc))
        };
    }

    private async Task<PagedResult<ReportRunRow>> HistoryAsync(UserScope scope, int page, CancellationToken ct)
    {
        var runs = scope.IsAdmin ? _db.ReportRuns : _db.ReportRuns.Where(r => r.GeneratedById == scope.UserId);
        var total = await runs.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)HistoryPageSize));
        page = Math.Clamp(page, 1, pages);

        var raw = await runs.OrderByDescending(r => r.GeneratedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * HistoryPageSize).Take(HistoryPageSize)
            .Select(r => new
            {
                r.Id, r.Report, r.Title, r.Format, r.AcademicYear, r.Term, r.Month, r.GeneratedAt, r.RowCount, r.AllLaboratories,
                By = r.GeneratedBy == null ? null : (r.GeneratedBy.DisplayName != "" ? r.GeneratedBy.DisplayName : r.GeneratedBy.Email)
            })
            .ToListAsync(ct);

        return new PagedResult<ReportRunRow>
        {
            Items = raw.Select(r => new ReportRunRow
            {
                Id = r.Id,
                Report = r.Report,
                Title = ReportCatalog.For(r.Report).Title,
                Format = r.Format,
                PeriodLabel = r.Month is DateOnly m ? AcademicCalendar.MonthLabel(m) : AcademicCalendar.Label(r.AcademicYear, r.Term),
                GeneratedBy = r.By ?? "A removed account",
                GeneratedAtLocal = LocalTime.FromUtc(r.GeneratedAt),
                RowCount = r.RowCount,
                AllLaboratories = r.AllLaboratories
            }).ToList(),
            Page = page,
            PageSize = HistoryPageSize,
            TotalCount = total
        };
    }

    // ---------------------------------------------------------------- generate / rebuild

    public async Task<ReportResult> GenerateAsync(GenerateReportForm form, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(LocalTime.FromUtc(nowUtc));
        var currentAy = AcademicCalendar.AcademicYearOf(today);

        if (!Enum.IsDefined(form.Report) || !Enum.IsDefined(form.Format) || !Enum.IsDefined(form.Term))
            return ReportResult.Invalid("Choose a report from the list.");
        if (form.Ay < 2000 || form.Ay > currentAy)
            return ReportResult.Invalid("Choose an academic year from the list.");

        DateOnly? month = null;
        if (form.Report == ReportKind.MostBorrowedInMonth)
        {
            if (!DateOnly.TryParseExact($"{form.Month}-01", "yyyy-MM-dd", Inv, DateTimeStyles.None, out var m))
                return ReportResult.Invalid("Choose a month for the Most Borrowed report.");
            if (m > new DateOnly(today.Year, today.Month, 1) || m.Year < 2000)
                return ReportResult.Invalid("Choose a month that has already started.");
            month = m;
        }

        var doc = await BuildAsync(form.Report, form.Ay, form.Term, month, scope, await NameOfAsync(scope.UserId, ct), nowUtc, ct);

        var run = new ReportRun
        {
            Report = form.Report,
            Format = form.Format,
            // A month report is filed under the month's own academic year and semester.
            AcademicYear = month is DateOnly my ? AcademicCalendar.AcademicYearOf(my) : form.Ay,
            Term = month is DateOnly mt ? AcademicCalendar.TermOf(mt) : form.Term,
            Month = month,
            GeneratedById = scope.UserId,
            AllLaboratories = scope.IsAdmin,
            GeneratedAt = nowUtc,
            RowCount = doc.MainRowCount,
            Title = doc.Title.Length > 200 ? doc.Title[..200] : doc.Title,
            Content = doc.ToJson()
        };
        _db.ReportRuns.Add(run);
        await _db.SaveChangesAsync(ct);
        return new ReportResult(doc, run.Id, null);
    }

    public async Task<ReportResult> OpenAsync(int runId, UserScope scope, CancellationToken ct = default)
    {
        var run = await _db.ReportRuns.FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null) return ReportResult.Missing();
        if (!scope.IsAdmin && run.GeneratedById != scope.UserId) return ReportResult.Missing(); // organizations: own reports only

        var doc = ReportDocument.FromJson(run.Content);
        return doc is null ? ReportResult.Missing() : new ReportResult(doc, run.Id, null);
    }

    // ---------------------------------------------------------------- building the reports

    private async Task<ReportDocument> BuildAsync(ReportKind kind, int ay, AcademicTerm term, DateOnly? month, UserScope scope,
                                                  string generatedBy, DateTime nowUtc, CancellationToken ct)
    {
        var info = ReportCatalog.For(kind);
        var (from, to) = month is DateOnly m ? (m, m.AddMonths(1)) : AcademicCalendar.Range(ay, term);
        var doc = new ReportDocument
        {
            Report = kind,
            Title = info.Title,
            PeriodLabel = month is DateOnly mm ? AcademicCalendar.MonthLabel(mm) : AcademicCalendar.Label(ay, term),
            ScopeLabel = await ScopeLabelAsync(scope, forDocument: true, ct),
            GeneratedBy = generatedBy,
            GeneratedAtLocal = LocalTime.FromUtc(nowUtc),
            Note = kind switch
            {
                ReportKind.BorrowingLog => "Requests by borrow date. \"Units\" counts every piece requested; times are Philippine time.",
                ReportKind.OverdueAndLate => "Requests returned after their deadline, and requests still out after it. Reminders = the ones sent by hand from Returns & Overdue.",
                ReportKind.Inventory => "Stock and condition as of when this report was made. Times borrowed and units lent count picked-up requests in the period.",
                ReportKind.LabUsage => "Counts requests by borrow date. Units lent and the most borrowed item count picked-up requests only.",
                ReportKind.MostBorrowedInMonth => "Ranked by units lent (picked-up requests only), then by times borrowed.",
                _ => "Compared with the same months of the previous academic year."
            }
        };

        var facts = await FactsAsync(scope, from, to, ct);
        switch (kind)
        {
            case ReportKind.BorrowingLog: doc.Sections.Add(BorrowingLog(facts, nowUtc)); break;
            case ReportKind.OverdueAndLate: doc.Sections.Add(await OverdueAndLateAsync(facts, nowUtc, ct)); break;
            case ReportKind.Inventory: doc.Sections.Add(await InventoryAsync(facts, scope, ct)); break;
            case ReportKind.LabUsage: doc.Sections.Add(await LabUsageAsync(facts, scope, nowUtc, ct)); break;
            case ReportKind.MostBorrowedInMonth: doc.Sections.Add(MostBorrowed(facts)); break;
            default: await AddSummaryAsync(doc, facts, ay, term, scope, nowUtc, ct); break;
        }
        return doc;
    }

    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", Inv);
    private static string When(DateTime? utc) => utc is DateTime d ? LocalTime.FromUtc(d).ToString("yyyy-MM-dd HH:mm", Inv) : "";
    private static string Items(RequestFact f) => string.Join("; ", f.Items.Select(i => $"{i.Name} x{i.Quantity}"));
    private static string N(int n) => n.ToString(Inv);
    private static string Pct(int? p) => p is int v ? $"{v}%" : "";

    private static string Result(RequestFact f, DateTime nowUtc) => f.Status switch
    {
        BorrowRequestStatus.Returned when f.ReturnedLate => $"Late by {BorrowTimeline.LateBy(f.ReturnedAt!.Value - f.DueAtUtc)}",
        BorrowRequestStatus.Returned => "On time",
        BorrowRequestStatus.Borrowed when nowUtc > f.DueAtUtc => $"Overdue by {BorrowTimeline.LateBy(nowUtc - f.DueAtUtc)}",
        _ => ""
    };

    private static ReportSection BorrowingLog(List<RequestFact> facts, DateTime nowUtc)
    {
        var s = new ReportSection
        {
            Title = "Borrowing log",
            Columns = ["Reference", "Borrow Date", "Borrower", "Type", "ID / Charter", "Laboratory", "Items", "Units", "Status", "Picked Up", "Returned", "Result", "Purpose"],
            NumberColumns = new HashSet<int> { 7 }
        };
        foreach (var f in facts)
            s.Rows.Add([BorrowRequest.FormatReference(f.Id), Date(f.BorrowDate), f.Borrower, f.Type.ToString(), f.Code ?? "", f.Lab,
                Items(f), N(f.Units), ReportStatus(f, nowUtc).ToString(), When(f.ReleasedAt), When(f.ReturnedAt),
                Result(f, nowUtc), f.Purpose]);
        return s;
    }

    private async Task<ReportSection> OverdueAndLateAsync(List<RequestFact> facts, DateTime nowUtc, CancellationToken ct)
    {
        var late = facts.Where(f => f.ReturnedLate || BorrowRules.IsOverdue(f.Status, f.DueAtUtc, nowUtc))
            .OrderBy(f => f.DueAtUtc).ThenBy(f => f.Id).ToList();

        var ids = late.Select(f => f.Id).ToList();
        var reminders = ids.Count == 0
            ? new List<int>()
            : await _db.Notifications
                .Where(n => n.Type == NotificationType.OverdueFollowUp && n.BorrowRequestId != null && ids.Contains(n.BorrowRequestId.Value)
                         && n.UserId == n.BorrowRequest!.BorrowerId)
                .Select(n => n.BorrowRequestId!.Value)
                .ToListAsync(ct);

        var s = new ReportSection
        {
            Title = "Overdue and late returns",
            Columns = ["Reference", "Borrow Date", "Borrower", "Type", "ID / Charter", "Email", "Contact Number", "Laboratory", "Items", "Units", "Due", "Returned", "Late By", "Reminders Sent"],
            NumberColumns = new HashSet<int> { 9, 13 }
        };
        foreach (var f in late)
        {
            var lateBy = f.Status == BorrowRequestStatus.Returned
                ? BorrowTimeline.LateBy(f.ReturnedAt!.Value - f.DueAtUtc)
                : $"{BorrowTimeline.LateBy(nowUtc - f.DueAtUtc)} (still out)";
            s.Rows.Add([BorrowRequest.FormatReference(f.Id), Date(f.BorrowDate), f.Borrower, f.Type.ToString(), f.Code ?? "",
                f.Email ?? "", PhoneNumberFormat.Display(f.Phone) ?? "", f.Lab, Items(f), N(f.Units), When(f.DueAtUtc),
                f.ReturnedAt is null ? "Not yet" : When(f.ReturnedAt), lateBy, N(reminders.Count(id => id == f.Id))]);
        }
        return s;
    }

    private async Task<ReportSection> InventoryAsync(List<RequestFact> facts, UserScope scope, CancellationToken ct)
    {
        var equipment = scope.IsAdmin ? _db.Equipment : _db.Equipment.Where(e => e.Laboratory!.OrganizationId == scope.UserId);
        var items = await equipment
            .OrderBy(e => e.Laboratory!.Name).ThenBy(e => e.Name)
            .Select(e => new
            {
                e.Id, e.Name, Category = e.Category!.Name, e.Brand, e.Model, Lab = e.Laboratory!.Name,
                e.Condition, e.TotalQuantity, e.AvailableQuantity, e.InRepairQuantity
            })
            .ToListAsync(ct);
        var stats = EquipmentStats(facts).ToDictionary(x => x.EquipmentId);

        var s = new ReportSection
        {
            Title = "Equipment inventory and condition",
            Columns = ["Equipment", "Category", "Brand / Model", "Laboratory", "Condition", "Total Units", "Available", "Out Now", "Times Borrowed", "Units Lent", "Last Borrowed"],
            NumberColumns = new HashSet<int> { 5, 6, 7, 8, 9 }
        };
        foreach (var e in items)
        {
            var st = stats.GetValueOrDefault(e.Id);
            s.Rows.Add([e.Name, e.Category, string.Join(" ", new[] { e.Brand, e.Model }.Where(x => !string.IsNullOrWhiteSpace(x))), e.Lab,
                // Units that came back damaged and are set aside show with the condition, e.g. "Good · 1 in repair"
                EquipmentRules.Label(e.Condition) + (e.InRepairQuantity > 0 ? $" · {e.InRepairQuantity} in repair" : ""),
                N(e.TotalQuantity), N(e.AvailableQuantity), N(Math.Max(0, e.TotalQuantity - e.AvailableQuantity - e.InRepairQuantity)),
                N(st?.Times ?? 0), N(st?.Units ?? 0), st is null ? "" : Date(st.LastBorrowed)]);
        }
        return s;
    }

    private async Task<ReportSection> LabUsageAsync(List<RequestFact> facts, UserScope scope, DateTime nowUtc, CancellationToken ct)
    {
        var labs = await LabsFor(scope).OrderBy(l => l.Name)
            .Select(l => new
            {
                l.Id, l.Name, l.Code,
                Org = l.Organization == null ? null : (l.Organization.DisplayName != "" ? l.Organization.DisplayName : l.Organization.Email),
                Items = l.Equipment.Count(),
                Units = l.Equipment.Sum(e => e.TotalQuantity)
            })
            .ToListAsync(ct);

        var s = new ReportSection
        {
            Title = "Laboratory usage",
            Columns = ["Laboratory", "Code", "Managed By", "Equipment Items", "Total Units", "Requests", "Picked Up", "Rejected", "Cancelled", "Expired",
                       "Units Lent", "Returned On Time", "Returned Late", "On-Time Rate", "Overdue Now", "Most Borrowed Item"],
            NumberColumns = new HashSet<int> { 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 }
        };
        foreach (var l in labs)
        {
            var mine = facts.Where(f => f.LabId == l.Id).ToList();
            var returned = mine.Count(f => f.Status == BorrowRequestStatus.Returned);
            var lateCount = mine.Count(f => f.ReturnedLate);
            var topItem = EquipmentStats(mine).FirstOrDefault();
            s.Rows.Add([l.Name, l.Code, l.Org ?? "Admin", N(l.Items), N(l.Units), N(mine.Count), N(mine.Count(f => f.PickedUp)),
                N(mine.Count(f => f.Status == BorrowRequestStatus.Rejected)),
                N(mine.Count(f => f.Status == BorrowRequestStatus.Cancelled && !f.Expired)), N(mine.Count(f => f.Expired)),
                N(mine.Where(f => f.PickedUp).Sum(f => f.Units)), N(returned - lateCount), N(lateCount), Pct(Percent(returned - lateCount, returned)),
                N(mine.Count(f => BorrowRules.IsOverdue(f.Status, f.DueAtUtc, nowUtc))),
                topItem is null ? "" : $"{topItem.Name} ({topItem.Units} units)"]);
        }
        return s;
    }

    private static ReportSection MostBorrowed(List<RequestFact> facts)
    {
        var s = new ReportSection
        {
            Title = "Most borrowed equipment",
            Columns = ["Rank", "Equipment", "Category", "Laboratory", "Units Lent", "Times Borrowed", "Borrowers"],
            NumberColumns = new HashSet<int> { 0, 4, 5, 6 }
        };
        var rank = 0;
        foreach (var e in EquipmentStats(facts))
            s.Rows.Add([N(++rank), e.Name, e.Category, e.Laboratory, N(e.Units), N(e.Times), N(e.Borrowers)]);
        return s;
    }

    private async Task AddSummaryAsync(ReportDocument doc, List<RequestFact> facts, int ay, AcademicTerm term, UserScope scope, DateTime nowUtc, CancellationToken ct)
    {
        var (pastAy, pastTerm) = AcademicCalendar.Previous(ay, term);
        var (pastFrom, pastTo) = AcademicCalendar.Range(pastAy, pastTerm);
        var pastDates = await RequestsFor(scope).Where(r => r.BorrowDate >= pastFrom && r.BorrowDate < pastTo)
            .Select(r => r.BorrowDate).ToListAsync(ct);
        var k = Kpis(facts, pastDates.Count, nowUtc);

        var overview = new ReportSection { Title = "Overview", Columns = ["Measure", "Value"], NumberColumns = new HashSet<int> { 1 } };
        overview.Rows.Add(["Borrow requests", N(k.Requests)]);
        overview.Rows.Add([$"Borrow requests in {AcademicCalendar.Label(pastAy, pastTerm)}", N(k.PreviousRequests)]);
        overview.Rows.Add(["Change vs last year", k.RequestsChangePercent is int c ? $"{(c > 0 ? "+" : "")}{c}%" : "no data last year"]);
        overview.Rows.Add(["Requests picked up", N(k.PickedUp)]);
        overview.Rows.Add(["Units lent", N(k.UnitsLent)]);
        overview.Rows.Add(["Returned on time", $"{k.ReturnedOnTime} of {k.Returned} ({Pct(k.OnTimePercent)})"]);
        overview.Rows.Add(["Borrowers", $"{k.Borrowers} ({k.StudentBorrowers} students, {k.OrganizationBorrowers} organizations)"]);
        overview.Rows.Add(["Overdue now", N(k.OverdueNow)]);
        doc.Sections.Add(overview);

        var monthly = new ReportSection { Title = "Requests per month", Columns = ["Month", "This period", "Same month last year"], NumberColumns = new HashSet<int> { 1, 2 } };
        foreach (var m in AcademicCalendar.Months(ay, term))
            monthly.Rows.Add([AcademicCalendar.MonthLabel(m),
                N(facts.Count(x => x.BorrowDate.Year == m.Year && x.BorrowDate.Month == m.Month)),
                N(pastDates.Count(d => d.Year == m.Year - 1 && d.Month == m.Month))]);
        doc.Sections.Add(monthly);

        var status = new ReportSection { Title = "Requests by status", Columns = ["Status", "Requests"], NumberColumns = new HashSet<int> { 1 } };
        foreach (var g in facts.GroupBy(x => ReportStatus(x, nowUtc)).OrderByDescending(g => g.Count()))
            status.Rows.Add([g.Key.ToString(), N(g.Count())]);
        doc.Sections.Add(status);

        var top = new ReportSection { Title = "Most borrowed equipment (top 5)", Columns = ["Rank", "Equipment", "Laboratory", "Units Lent", "Times Borrowed"], NumberColumns = new HashSet<int> { 0, 3, 4 } };
        var rank = 0;
        foreach (var e in EquipmentStats(facts).Take(5))
            top.Rows.Add([N(++rank), e.Name, e.Laboratory, N(e.Units), N(e.Times)]);
        doc.Sections.Add(top);

        var labs = await LabUsageAsync(facts, scope, nowUtc, ct);
        var labSection = new ReportSection { Title = "Laboratories", Columns = ["Laboratory", "Requests", "Units Lent", "On-Time Rate", "Overdue Now"], NumberColumns = new HashSet<int> { 1, 2, 3, 4 } };
        foreach (var row in labs.Rows)
            labSection.Rows.Add([row[0], row[5], row[9], row[12], row[13]]);
        doc.Sections.Add(labSection);
    }
}
