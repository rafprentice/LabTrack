# Borrow Requests module

URL: **`/BorrowRequests`** (Admin: every laboratory; Organization: only its own laboratories).
On a request's page, whoever handles the laboratory (its Organization, or the Admin for a lab without one) can
**Approve**, **Reject** (with a reason), **Cancel approval** (with a reason), **Mark as picked up** and **Mark as returned**. See [REQUEST-EQUIPMENT.md](REQUEST-EQUIPMENT.md).

## Rules

| Rule | Where |
|---|---|
| One request = one laboratory | `BorrowRequest.LaboratoryId` |
| Same-day borrowing, return by **9:00 PM** Philippine time | `BorrowRules.DueAtUtc`, `BorrowingOptions.ReturnTime` |
| A borrowed request becomes **Overdue** after 9:00 PM (not stored, calculated) | `BorrowRules.DisplayStatus` |
| Status flow: Pending → Approved → Borrowed → Returned; Pending → Rejected; Pending/Approved → Cancelled | `BorrowRules.CanChange` |
| Stock goes down when items are picked up and back up when they are returned | `BorrowingWorkflow.PickUpAsync` / `ReturnAsync` |
| Approving holds units for today: other students see fewer "left today" | `BorrowWorkflowRules.Requestable` |

## Notifications

| When | Who | Message |
|---|---|---|
| Items picked up | Borrower | "Return by 9:00 PM today" |
| **8:00 PM** (1 hour before), if not returned | Borrower | "Please return … before 9:00 PM today" |
| After **9:00 PM**, if not returned | Borrower and the lab's Organization | "Your borrowed items are overdue" / "BR-00012 is overdue" |
| **Send reminder** on Returns & Overdue (at most once an hour) | Borrower (and the lab's Organization when the Admin sends it) | "Reminder: please return your borrowed items" |
| **8:30 PM**, approved but not picked up | The lab's Organization (or the Admin) | "BR-00012 not picked up yet" |
| **9:00 PM**, still not picked up | Borrower; the request is closed as Cancelled ("Not picked up by 9:00 PM") | "Request expired" |

`BorrowReminderService` (a background service) checks every minute. Each reminder and overdue notice is sent once
(`ReminderSentAt`, `OverdueNoticeSentAt`). Notifications are saved in the `Notifications` table; students and
organizations will see them in their portals. The Admin sees when they were sent in each request's **History**.

Change the times in `appsettings.json`:

```json
"Borrowing": { "ReturnTime": "21:00", "ReminderMinutesBefore": 60, "PickUpNoticeMinutesBefore": 30 }
```

## Data model

```
ApplicationUser (borrower) 1 ──< BorrowRequest >── 1 Laboratory
BorrowRequest 1 ──< BorrowRequestItem >── 1 Equipment      (many-to-many: requests <-> equipment)
ApplicationUser 1 ──< Notification >── 0..1 BorrowRequest
```

Equipment that appears in any request can't be deleted or moved to another lab (it would erase or mix up history).
Set its condition to Damaged or Under Maintenance to stop lending it.

## Demo data (Development only)

Start over with only the demo data (stop the app first; your old database is copied to `LabTrack/backups`):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\reset-demo.ps1
```

`run.ps1 -Demo` loads the same data into the database you already have (once).

Small, but something for every page: 2 organizations, 6 students, 3 laboratories, 10 equipment items and about
30 borrow requests (about 5 a month for the last four months, plus today's). Password for all demo accounts: **Demo@12345**.

| Role | Email |
|---|---|
| Organization | `physics.society@labtrack.local` (runs Physics Laboratory) |
| Organization | `robotics.club@labtrack.local` (runs Robotics Lab) |
| Student | `juan.delacruz@labtrack.local` (ID 26857575), `maria.santos@labtrack.local`, `luis.reyes@labtrack.local`, `chloe.sanchez@labtrack.local`, `mark.garcia@labtrack.local`, `ana.ramos@labtrack.local` |

What there is to show:

| Where | Demo data |
|---|---|
| Today (Physics Society) | 1 request to approve (Mark), 1 overdue since yesterday (Luis), 1 out now with a reported problem (Juan: "The probe is loose"), 1 returned today with a damaged microscope |
| Today (Robotics Club) | 1 to approve (Chloe), 1 to hand out with a pick-up code (Ana), 1 partly returned (Maria: Arduino kits back, servos still out) |
| Today (Admin) | Computer Laboratory 4: 1 to hand out (Maria), 1 out now (Robotics Club borrowing), 1 returned today |
| Student dashboard | Ana: pick-up code to show; Juan: items out, "Something wrong?"; Luis: overdue |
| Equipment | Compound Microscope: 1 in repair; Soldering Station under maintenance; Digital Oscilloscope needs repair |
| Reports | August to today: returned (some late), not approved, cancelled, expired |
| Closed days | Physics Laboratory closed on Sundays; upcoming school holidays; a Robotics Lab inventory day |

A lab that is closed on the day you load the data gets its requests for today moved to Computer Laboratory 4.
