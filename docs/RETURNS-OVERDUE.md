# Returns & Overdue

Page: **Returns & Overdue** in the sidebar (`/Returns`). Admin sees every laboratory; an Organization sees only its own laboratories.

## What the page shows

| Part | What it shows |
|---|---|
| **Due by 9:00 PM** card | Requests still out that are not late yet, units out, and time left until 9:00 PM |
| **Overdue now** card | Requests not returned by their deadline, and how long the oldest one has been overdue |
| **Returned today** card | Requests returned today, and how many of them were late |
| **On-time rate** card | Share of this month's returns that came back by 9:00 PM (e.g. 14 of 16 = 88%) |
| **Overdue** tab (default) | Overdue the longest first: how late, the borrower's email, when they were notified, reminders sent, **Send reminder** |
| **Due tonight** tab | Items out today: time left, pick-up time, whether the 8:00 PM reminder went out |
| **Returned** tab | Latest returns first, each marked **On time** or **Late by …**; filter by return date and on time / late |
| **Repeat late borrowers** | Borrowers late at least 2 times in the last 90 days (returned late, or overdue now) |
| **Reminders & notices** | The latest 8:00 PM reminders, overdue notices and hand-sent reminders |

Search (BR number, borrower, Student ID, email, item), laboratory and borrower-type filters, paging (10 per page) and **Export CSV** work on every tab.

## Send reminder (overdue requests only)

| Rule | Where |
|---|---|
| Only for a request that is **Borrowed** and past its deadline | `ReturnRules.FollowUp` |
| Not before LabTrack's automatic overdue notice (sent right after 9:00 PM) | `FollowUpState.WaitingForAutomaticNotice` |
| At most **once per hour**, counted from the last time the borrower was told (automatic notice or reminder) | `ReturnRules.FollowUpCooldown` |
| Admin sends it → the borrower **and** the lab's Organization get a notification | `ReturnsService.SendReminderAsync` |
| Organization sends it (its own lab only) → the borrower gets a notification | same |
| Every reminder is saved with who sent it and shows in the request's **History** | `Notification.SenderId`, `BorrowTimeline` |

The button is also on the request's details page (red overdue banner). Sending is a POST with an anti-forgery token, and the page only redirects back to LabTrack pages.

Approving, recording a pick-up and recording a return are on each request's page and on **Today**, for whoever handles that laboratory (see [REQUEST-EQUIPMENT.md](REQUEST-EQUIPMENT.md) and [RETURN-CHECKS.md](RETURN-CHECKS.md)). A request returned in parts stays here with only the units still out.

## Data

No new tables. The migration `AddNotificationSender` adds one column:

```
Notification.SenderId  (nullable, -> AspNetUsers, ON DELETE SET NULL)   null = sent automatically by LabTrack
NotificationType.OverdueFollowUp                                            new value, stored as text
```

## Tests

`LabTrack.Tests/ReturnRulesTests.cs`: late vs on time at exactly 9:00 PM, the reminder waits for the automatic notice, the one-hour limit (from the notice and from the last reminder), on-time percent rounding, time left, item summaries, repeat late borrowers, tab links, and reminders in the history.
