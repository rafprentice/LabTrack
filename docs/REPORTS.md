# Reports & Analytics

Page: **Reports** in the sidebar (`/Reports`). Admin sees every laboratory; an Organization sees only its own laboratories and its own reports.

![Reports & Analytics](screenshots/reports.png)

## Period: the academic year (August to May)

Pick the **academic year** and **semester** at the top. Every card, chart and report on the page follows that choice.

| Choice | Dates (AY 2026–2027) |
|---|---|
| Whole year | Aug 1, 2026 – Jul 31, 2027 |
| 1st Semester | Aug – Dec 2026 |
| 2nd Semester | Jan – May 2027 |
| Summer | Jun – Jul 2027 |

Requests are counted by their **borrow date**. "vs last year" compares the same part of the previous academic year (`AcademicCalendar`).

## What the page shows

| Part | What it shows |
|---|---|
| **Borrow Requests** card | Requests in the period, and the change vs the same period last academic year |
| **Units Lent** card | Units of equipment in requests that were picked up (Borrowed or Returned) |
| **On-Time Returns** card | Share of returned requests that came back by the deadline (e.g. 50 of 58 = 86%) |
| **Borrowers** card | Different students and organizations who borrowed, and how many requests are overdue now |
| **Borrow Requests per Month** | One pair of bars per month: this academic year vs last |
| **Requests by Status** | Pending, approved, borrowed, overdue, returned, rejected, cancelled, and **expired** (approved but not picked up by 9:00 PM) |
| **Most Borrowed Equipment** | Top 5 by units lent |
| **Laboratory Activity** | Requests, units lent, on-time rate and overdue now, per laboratory |
| **Download a Report** | The five reports below, each as **CSV** or **PDF** |
| **Report History** | Every report generated, newest first, with **Download again** (CSV or PDF) |

**Export CSV / Export PDF** at the top save the page itself (the Summary report).

## The reports

| Report | One row per | Columns |
|---|---|---|
| Borrowing Log | request | Reference, borrow date, borrower, type, Student ID / charter code, laboratory, items, units, status, picked up, returned, on time / late, purpose |
| Overdue & Late Returns | request returned late or still overdue | Reference, borrower, email, contact number, laboratory, items, due, returned, late by, reminders sent |
| Equipment Inventory & Condition | equipment item | Category, brand / model, laboratory, condition (with "· 1 in repair"), total, available, out now, times borrowed, units lent, last borrowed |
| Laboratory Usage Summary | laboratory | Managed by, equipment, requests, picked up, rejected, cancelled, expired, units lent, on time, late, on-time rate, overdue now, most borrowed item |
| Most Borrowed in a Month | equipment item | Rank, units lent, times borrowed, different borrowers (choose the month) |

- **CSV** downloads a file for Excel (UTF-8, so names and dashes show correctly). Text that starts with `=`, `+`, `-` or `@` gets a leading `'` so Excel never runs it as a formula.
- **PDF** opens a print page (A4 landscape) in a new tab and the print window opens. Set **Destination** to **Save as PDF**. The PDF is named after the report, e.g. `labtrack-borrowing-log-ay-2026-2027`.

## Report History

Each report generated is saved in the `ReportRuns` table with who made it, when, the period, the format, and a copy of the report itself. **Download again** gives exactly the same figures as the first time, even after more borrowing happens. Organizations see only their own reports; the Admin sees everyone's (marked "own labs" when an Organization made it).

## Activity Log

Page: `/Reports/AuditLogs` (**Activity log** on the Reports page, and **View all audit logs** on the Dashboard).

![Activity Log](screenshots/activity-log.png)

Everything that happened in the chosen period, newest first, with tabs, search and **Export CSV**:

| Tab | Entries |
|---|---|
| Borrowing | requested, approved, rejected, picked up, cancelled |
| Returns | 8:00 PM reminder, became overdue, overdue notice, reminders sent by hand, returned on time / late |
| Accounts (Admin only) | signed up, activated, rejected, deactivated |
| Reports | each report generated (opens the saved report) |

The log is built from the dates LabTrack already saves on each record, so it needs no extra table. For accounts only the latest status change of each account is saved, so older changes of the same account are not listed.

## Who can do what

| | Admin | Organization |
|---|---|---|
| Page, cards and charts | all laboratories | own laboratories |
| Generate reports | all laboratories | own laboratories |
| Report History | everyone's reports | own reports |
| Activity Log | everything | own laboratories' requests and own reports |

Generating a report is a POST with an anti-forgery token. A report from someone else's history returns 404 for an Organization.

![PDF report](screenshots/report-pdf.png)

## Data

The migration `AddReportRuns` adds one table:

```
ReportRuns
  Id, Report (text, e.g. "BorrowingLog"), Format ("Csv" / "Pdf"),
  AcademicYear (2026 = AY 2026–2027), Term ("WholeYear" / "First" / "Second" / "Summer"),
  Month (Most Borrowed in a Month only), GeneratedById (-> AspNetUsers, ON DELETE SET NULL),
  AllLaboratories, GeneratedAt (UTC), RowCount, Title, Content (the saved report, JSON)
```

## Tests

`LabTrack.Tests/ReportRulesTests.cs`: academic year and semester boundaries (every day of the year is in exactly one term), month lists, labels, change vs last year rounding, file names, CSV (BOM, titled tables, quoting, formula protection), the saved copy in Report History comes back unchanged, and Activity Log sentences.
