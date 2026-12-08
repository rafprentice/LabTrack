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

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1 -Demo
```

Loads once: 2 organizations, 6 students, 3 laboratories, 10 equipment items and about 75 borrow requests over the
last six months in every status. Password for all demo accounts: **Demo@12345**.

| Role | Email |
|---|---|
| Organization | `physics.society@labtrack.local` (runs Physics Laboratory) |
| Organization | `robotics.club@labtrack.local` (runs Robotics Lab) |
| Student | `juan.delacruz@labtrack.local` (ID 26857575), `maria.santos@labtrack.local`, `luis.reyes@labtrack.local`, `chloe.sanchez@labtrack.local`, `mark.garcia@labtrack.local`, `ana.ramos@labtrack.local` |

To start over: stop the app, delete `LabTrack/app.db`, and run with `-Demo` again.
