# Return checks, pick-up codes and Today

What happens around the counter: the lab hands items out with a **pick-up code**, records what comes back (**all of it, part of it, damaged or missing**), and works the day from **Today**. Student and lab pages **refresh by themselves**.

![Record the return](screenshots/record-return.png)

## Pick-up code

- When a lab approves a request, LabTrack makes a 6-character code, e.g. **K7P-2QX** (no 0/O or 1/I/L, so it's easy to read out).
- The student sees it on the dashboard's **Ready to Pick Up** card, on the request's page, and in the "Request approved" notification. The lab never sees it.
- **Mark as picked up** (request page) and **Hand out** (Today) need the code. Case, spaces and the dash don't matter. A wrong code shows "That pick-up code doesn't match".
- Requests approved before this update have no code and don't need one.

## Recording a return

On a borrowed request's page (**Next step**) or on Today:

- **All back, nothing wrong**: one click, as before.
- **Record the return** (`#record-return` on the request page): for each item still out, how many came back **fine**, **damaged** or **missing**, plus a **note** (required for damaged or missing units; the student sees it). Save stays off until the numbers make sense.

| What came back | Stock | Request |
|---|---|---|
| Fine | Back on the shelf (`AvailableQuantity` up) | |
| Damaged | Set aside (`InRepairQuantity` up), not lent until the lab puts it back | |
| Missing | Taken off the total (`TotalQuantity` down) | |
| Something still out | | Stays **Borrowed**, and becomes overdue after 9:00 PM like before. Reminders and overdue notices list only what's still out. |
| Nothing left out | | **Returned**, on time or late (by the time the last part came back) |

The student gets "Part of your items returned" (with what's still out), "Items returned", or "Return recorded, with a problem" (with the note). When an organization records damaged or missing units, the Admin gets an alert. The request's **History** shows each part ("Partly returned …") and the final "Returned" with any problem.

Damaged units appear on the equipment page as **In repair**, with **Back on the shelf** (fixed) and **Write off** (can't be fixed: taken off the total). See [EQUIPMENT.md](EQUIPMENT.md).

## Today (labs)

`/BorrowRequests/Today`, first in the Organization sidebar and second in the Admin's. It shows the requests of the labs **you handle** (an organization's own labs; for the Admin, labs without an organization), with a lab filter when there is more than one.

![Today](screenshots/today.png)

| Section | What | Actions on the card |
|---|---|---|
| To approve | Pending requests for today | **Approve**, **Reject…** (reason) |
| To hand out | Approved, not picked up | Pick-up code + **Hand out** |
| Overdue | Out past 9:00 PM | **All back, all fine**, **Part / damaged / missing…** |
| Out now | Picked up, due tonight | Same |

Plus "N returned today". Actions return to Today with the result at the top.

## Live refresh

The student dashboard, My Requests, a student's request page and Today ask the server every 15 seconds (only while the tab is visible) whether anything changed (`/Student/Live`, `/BorrowRequests/Live`). If it did, the page reloads. If you're typing or have something open (a form, the bell, a pop-up), a small **"Something changed on this page. Refresh"** bar appears instead.

## Expired in Reports and the Activity Log

Approvals nobody picked up by 9:00 PM are saved as Cancelled with the note "Not picked up by 9:00 PM". Reports now count them separately: **Expired (not picked up)** in Requests by Status, an **Expired** column in the Laboratory Usage Summary, and "Expired" in the Borrowing Log. The Activity Log shows "BR-00076 expired: not picked up in time".

## Data (migration `AddReturnChecks`)

| Table | New |
|---|---|
| `BorrowRequestItems` | `ReturnedQuantity`, `DamagedQuantity`, `MissingQuantity` (0 by default), check: they never add up to more than `Quantity` |
| `Equipment` | `InRepairQuantity` (0 by default); check: Available + In repair ≤ Total, Total ≥ 0 |
| `BorrowRequests` | `PickUpCode` (6 characters, empty for old approvals) |
| `ReturnRecords` (new) | One row each time a lab records items coming back: when, who, fine / damaged / missing counts, summary, note |

Existing data needs nothing: requests returned before this update count as complete and fine.

## Tests

`LabTrack.Tests/ReturnCheckRulesTests.cs`: what's still out, old returns counting as complete, partial returns, too many / negative numbers, the note for damaged or missing units, the summary text, pick-up codes (alphabet, format, matching), and quantities with units in repair.
