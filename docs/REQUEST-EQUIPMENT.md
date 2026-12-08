# Request Equipment and the laboratory's actions

Students request equipment from the Student portal. The laboratory that lends it approves or rejects the request, then records the pick-up and the return. Borrowing is same-day: everything goes back by **9:00 PM**.

![Request Equipment](screenshots/request-equipment.png)

## Student: Request Equipment

Open it from **Request Equipment** in the sidebar, or the big **Request Equipment** button on the dashboard (`/Student/Request`).

1. **Choose a laboratory.** Each lab card shows its room, who approves (its organization, or the Admin), and how many units can still be borrowed today. One request is for one laboratory; switching labs asks before clearing the items you picked.
2. **Pick items.** Each item shows its category, condition and how many are **left today**. Use **−** / **+** (0 to 5, or fewer if fewer are left). Search and the category filter narrow the list. Damaged or under-maintenance items can't be borrowed.
3. **Your request.** The summary lists the picked items, the number of items and units, and asks what the items are for (required, up to 300 characters). On phones and tablets, a bar at the bottom shows the count and jumps to the summary.
4. **Review request** (`/Student/Request/Review`). Shows everything before it is sent. **Back to edit** keeps your choices; **Send request** creates it as **Pending**.

After sending, the request page opens with "Waiting for … to approve your request". The student can **Cancel request** there until the items are picked up.

| Rule | Value | Where |
|---|---|---|
| Units of one item per request | up to **5** | `BorrowWorkflowRules.MaxUnitsPerItem` |
| Different items per request | up to **10** | `BorrowWorkflowRules.MaxItemsPerRequest` |
| Purpose | required, up to 300 characters | `BorrowWorkflowRules.Validate` |
| Borrow date | today only, return by 9:00 PM | `BorrowRules.DueAtUtc` |
| Requests close | at **9:00 PM** ("Requests reopen tomorrow") | `BorrowWorkflowRules.IsOpen` |
| Overdue items | no new requests until they are returned ("Return BR-00067 first") | `BorrowingWorkflow` |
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
| Approved (today, before 9:00 PM) | **Mark as picked up** | Stock goes down. The student gets "Return by 9:00 PM today". |
| Borrowed or overdue | **Mark as returned** | Stock goes back up. Recorded as on time or late. The student gets "Items returned". |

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
| Approved / rejected | The student; the Admin also gets an alert when an organization decides | "Request approved" / "Request not approved" |
| Picked up | The student | "Return by 9:00 PM today" |
| Returned | The student | "Items returned" |

The 8:00 PM reminder and the overdue notice after 9:00 PM work as before (`BorrowReminderService`).

## Data

No database changes. Two new notification types, `NewRequest` and `RequestDecision`, are stored as text in the existing `Notifications.Type` column.

## Code

| File | What |
|---|---|
| `Services/Borrowing/BorrowWorkflowRules.cs` | Limits, stock, cut-off, validation, who may do what (no database code) |
| `Services/Borrowing/BorrowingWorkflow.cs` | Catalog, review, send, cancel, approve, reject, picked up, returned, ready to pick up |
| `Controllers/StudentController.cs` | `/Student/Request`, `/Student/Request/Review`, `/Student/Request/Edit`, `/Student/Request/Submit`, `/Student/Requests/12/Cancel` |
| `Controllers/BorrowRequestsController.cs` | `POST /BorrowRequests/Approve/12`, `Reject/12`, `PickUp/12`, `Return/12` |
| `Views/Student/Request.cshtml`, `Review.cshtml` | The two steps |
| `wwwroot/js/student-request.js`, `student-dashboard.js` | − / + buttons, live summary, filters, bottom bar; dashboard countdowns |

All forms are POST with an anti-forgery token, and buttons can't be pressed twice.

## Tests

`LabTrack.Tests/BorrowWorkflowRulesTests.cs`: left today (approvals for today count, damaged items are 0), the 5-unit cap, open until 8:59 PM and closed at 9:00 PM, validation messages per item, who handles a laboratory, and when Approve, Reject, Picked up, Returned and Cancel are allowed.
