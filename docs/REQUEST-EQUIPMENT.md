# Request Equipment and the laboratory's actions

Students request equipment from the Student portal. The laboratory that lends it approves or rejects the request, then records the pick-up and the return. Borrowing is same-day: everything goes back by **9:00 PM**.

![Request Equipment](screenshots/request-equipment.png)

## Student: Request Equipment

Open it from **Request Equipment** in the sidebar, or the big **Request Equipment** button on the dashboard (`/Student/Request`).

1. **Choose a laboratory.** Each lab card shows its room, who approves (its organization, or the Admin), and how many units can still be borrowed today. A lab that's closed today shows **Closed today · reason** and can't be requested from (see [SHOULD-FEATURES.md](SHOULD-FEATURES.md#closed-days)). One request is for one laboratory; switching labs asks before clearing the items you picked.
2. **Pick items.** Each item shows its category, condition and how many are **left today** ("Only 2 left today" in amber when 1 or 2 are left). Use **−** / **+** (0 to 5, or fewer if fewer are left). **Details** (or the photo) opens a pop-up with the photo, brand and model, condition, description and what's left, with **Add 1**. Search and the category filter narrow the list. Damaged or under-maintenance items can't be borrowed.
   ![Item details](screenshots/request-item-details.png)
3. **Your request.** The summary lists the picked items, the number of items and units, and asks what the items are for (required, up to 300 characters). On phones and tablets, a bar at the bottom shows the count and jumps to the summary.
4. **Review request** (`/Student/Request/Review`). Shows everything before it is sent. **Back to edit** keeps your choices; **Send request** creates it as **Pending**.

After sending, the request page opens with "Waiting for … to approve your request". From there the student can:

- **Edit request** while it's pending (today, before 9:00 PM): change items, quantities and purpose. The laboratory stays the same, and it gets a "BR-00077 was changed" notification. Once the lab approves or rejects, editing closes.
- **Cancel request** until the items are picked up.
- **Print slip** once approved, and **Something wrong?** while the items are out (see [SHOULD-FEATURES.md](SHOULD-FEATURES.md)).
- **Request again** on a finished request (returned, not approved or cancelled), also from **Again** in My Requests: a new request for today with the same laboratory, items and purpose. Quantities are lowered to what's left today, and the page says what changed ("Projector lowered to ×1").

| Rule | Value | Where |
|---|---|---|
| Units of one item per request | up to **5** | `BorrowWorkflowRules.MaxUnitsPerItem` |
| Different items per request | up to **10** | `BorrowWorkflowRules.MaxItemsPerRequest` |
| Purpose | required, up to 300 characters | `BorrowWorkflowRules.Validate` |
| Borrow date | today only, return by 9:00 PM | `BorrowRules.DueAtUtc` |
| Requests close | at **9:00 PM** ("Requests reopen tomorrow") | `BorrowWorkflowRules.IsOpen` |
| Overdue items | no new requests until they are returned ("Return BR-00067 first") | `BorrowingWorkflow` |
| Closed days | no requests from a lab on its weekly closed days, school holidays or its own closed dates | `LabCalendarRules.ClosedReason` |
| Edit | pending, for today, before 9:00 PM, same laboratory | `BorrowWorkflowRules.CanEdit` |
| "Only 2 left today" | 1 or 2 left | `BorrowWorkflowRules.IsLowStock` |
| Left today | units on the shelf minus units approved for today and not picked up yet | `BorrowWorkflowRules.Requestable` |

Everything is checked again on the server when the request is reviewed and when it is sent (quantities, stock, items from another laboratory, overdue items, the 9:00 PM cut-off).

## Student dashboard

| Part | What it shows |
|---|---|
| **Request Equipment** button | The main action. Under it: "Borrow today, return by 9:00 PM", or why requests are closed right now |
| **Ready to Pick Up** card | Approved requests to collect today: laboratory, room, who approved it and when, the items, and time left before 9:00 PM |
| Countdowns | "6 h 30 min left" updates by itself every 15 seconds (uses the server's clock) |

## Laboratory: Approve, Reject, Picked up, Returned

On a request's page (`/BorrowRequests/Details/12`) the **Next step** card shows only what can be done now:

| Status | Action | What happens |
|---|---|---|
| Pending (today, before 9:00 PM) | **Approve request** | Checks stock again (other approvals for today count). The units are held for the student. The student gets "Request approved". |
| Pending | **Reject…** | A reason is required (up to 300 characters). The student sees it on the request and gets "Request not approved". |
| Approved (today, before 9:00 PM) | **Mark as picked up** | The student's **pick-up code** is required. Stock goes down. The student gets "Return by 9:00 PM today". |
| Approved | **Cancel approval…** | A reason is required (e.g. the item broke). The units are free again. The student gets "Request cancelled by the lab" with the reason. |
| Borrowed or overdue | **All back, nothing wrong** or **Record the return** | Everything back, or part of it and/or damaged / missing units (see [RETURN-CHECKS.md](RETURN-CHECKS.md)). Recorded as on time or late. The student gets "Items returned" or what came back. |

### Approvals nobody picks up

| When | What happens |
|---|---|
| **8:30 PM** (30 minutes before the return time) | The lab's organization (or the Admin) gets "BR-00077 not picked up yet", once per request. |
| **9:00 PM** | The approval ends: the request becomes **Cancelled** with the note "Not picked up by 9:00 PM", and the student gets "Request expired". It shows as "Expired" in the request's history and "LabTrack closed BR-00077" in the Activity Log. |

The once-a-minute borrowing check (`BorrowNotifier`, run by `BorrowReminderService`) does both. Requests that expired more than a day ago (e.g. the app was off) are closed without a notification. Change the 8:30 PM notice in `appsettings.json`: `"Borrowing": { "PickUpNoticeMinutesBefore": 30 }`.

A cancelled request's note tells who closed it (`BorrowWorkflowRules.WhoCancelled`): no note = the student, "Not picked up by …" = expired, anything else = the laboratory's reason. No new column is needed.

![Lab actions](screenshots/request-lab-actions.png)

### Who handles a request

| Laboratory | Who approves and records | Others |
|---|---|---|
| Has an organization (e.g. Physics Laboratory → Physics Society) | That organization | The Admin sees the request but no buttons ("Physics Society approves and records pick-ups and returns for this lab"). Other organizations get 404. |
| No organization (e.g. Computer Laboratory 4) | The Admin | Organizations get 404. |

`BorrowWorkflowRules.CanManage` decides this, and every action checks it again on the server.

## Notifications

| When | Who | Title |
|---|---|---|
| A student sends a request | The lab's organization (or the Admin for labs without one) | "New request BR-00077" |
| A student cancels | Same | "BR-00077 was cancelled" |
| A student changes a pending request | The lab | "BR-00077 was changed" |
| Approved / rejected | The student; the Admin also gets an alert when an organization decides | "Request approved" / "Request not approved" |
| Approval cancelled by the lab | The student; the Admin gets an alert when an organization does it | "Request cancelled by the lab" |
| 8:30 PM, approved but not picked up | The lab | "BR-00077 not picked up yet" |
| 9:00 PM, still not picked up | The student | "Request expired" |
| Picked up | The student | "Return by 9:00 PM today" |
| Returned | The student | "Items returned" |

The 8:00 PM reminder and the overdue notice after 9:00 PM work as before (`BorrowReminderService`).

## Data

No database changes. New notification types (`NewRequest`, `RequestDecision`, `PickUpPending`) are stored as text in the existing `Notifications.Type` column. Expired and lab-cancelled requests use the existing `Status = Cancelled`, `CancelledAt` and `DecisionNote` columns, so Reports count them as cancelled.

## Code

| File | What |
|---|---|
| `Services/Borrowing/BorrowWorkflowRules.cs` | Limits, stock, cut-off, validation, who may do what (no database code) |
| `Services/Borrowing/BorrowingWorkflow.cs` | Catalog, review, send, cancel, approve, reject, picked up, returned, ready to pick up |
| `Services/Borrowing/BorrowNotifier.cs` | 8:30 PM notice to the lab, 9:00 PM expiry (plus the existing reminders and overdue notices) |
| `Controllers/StudentController.cs` | `/Student/Request`, `/Student/Request?again=12`, `/Student/Requests/12/Edit`, `/Student/Request/Review`, `/Student/Request/Edit`, `/Student/Request/Submit`, `/Student/Requests/12/Cancel` |
| `Controllers/BorrowRequestsController.cs` | `POST /BorrowRequests/Approve/12`, `Reject/12`, `CancelApproval/12`, `PickUp/12`, `Return/12` |
| `Views/Student/Request.cshtml`, `Review.cshtml` | The two steps |
| `wwwroot/js/student-request.js`, `student-dashboard.js` | − / + buttons, item details pop-up, live summary, filters, bottom bar; dashboard countdowns |

All forms are POST with an anti-forgery token, and buttons can't be pressed twice.

## Tests

`LabTrack.Tests/BorrowWorkflowRulesTests.cs`: left today (approvals for today count, damaged items are 0), the 5-unit cap, open until 8:59 PM and closed at 9:00 PM, validation messages per item, who handles a laboratory, when Approve, Reject, Picked up, Returned and Cancel are allowed, the 8:30 PM notice window, expiry at exactly 9:00 PM, who cancelled a request and what the student sees, when Edit and Request again are allowed, and the low-stock warning.
