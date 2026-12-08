# Student Portal

Students log in (or sign up) and land on their **Dashboard** (`/Student`). The portal uses the same blue sidebar as the Admin and laboratory pages, with **Dashboard**, **Request Equipment**, **My Requests**, the notification bell, **Settings** and **Log out**. A student only ever sees their own requests.

![Student dashboard](screenshots/student-dashboard.png)

## Dashboard

| Part | What it shows |
|---|---|
| Greeting | Today's date, "Good morning/afternoon/evening", course, year level and Student ID |
| **Request Equipment** button | The main action of the page; under it, "Borrow today, return by 9:00 PM" or why requests are closed (overdue items, after 9:00 PM) |
| Overdue banner (red) | Only when something is overdue: what, from which laboratory, due when, and how late |
| **Borrowed Now** card | Units out now and time left until 9:00 PM (or how many are overdue) |
| **Waiting for Approval** card | Pending requests, and how many approved requests can be picked up today |
| **On-Time Returns** card | Share of returns made by 9:00 PM (e.g. 11 of 12 = 92%) |
| **Semester** card | Requests this semester (academic year Aug–May) and units borrowed |
| **Ready to Pick Up** | Approved requests to collect today: laboratory, room, who approved it, the items, time left before 9:00 PM |
| Borrowed Now | Each request still out: laboratory, items, when it was picked up, time left or "Overdue by …" (the countdowns update by themselves) |
| My Recent Requests | The latest 6 requests with status and what it means now ("Pick it up today", "Return by 9:00 PM today", "On time", "Late by 11 min", the lab's note if not approved) |
| Notifications | The latest 4; click one to open it |
| Borrowing Rules | Same-day borrowing, return by 9:00 PM, the 8:00 PM reminder, late returns are recorded, each laboratory approves its own requests |

The top search box searches **My Requests** (BR number, laboratory, equipment or purpose).

## My Requests

`/Student/Requests`: every request, newest first, 10 per page, with tabs **All**, **Active** (pending, approved, borrowed), **Returned**, and **Not approved & cancelled**, plus search.

Each request opens its own page (`/Student/Requests/12`): a banner saying what to do (wait for approval, pick up today, return by 9:00 PM, overdue), the equipment, the purpose, the laboratory's note, the laboratory and who manages it, the schedule, and **What happened** step by step (requested, approved, picked up, reminder, overdue, returned). Pending requests have **Edit request**; pending and approved ones have **Cancel request** until the items are picked up; finished ones have **Request again** (also **Again** in the list). An expired approval or one the lab cancelled says why.

![Student request](screenshots/student-request.png)

Another student's request returns 404, and the Admin / laboratory pages are closed to students.

## Notifications and Settings for students

- The bell works the same as for the Admin; a student's notifications (return by 9:00 PM, the 8:00 PM reminder, overdue notices, reminders from the lab, request updates) open the request in the Student portal.
- **Settings**: course, year level, address, contact number and email (the current password is needed to change the email), and change password. Name, Student ID and birthday are shown but only the Admin can correct them. The Admin gets an "Account details changed" alert listing what changed.

## Request Equipment

Pick a laboratory, up to 5 of each item (with a details pop-up for each), say what it's for, review, and send. Each laboratory approves its own requests and records pick-ups and returns. Approvals nobody picks up end at 9:00 PM. See [REQUEST-EQUIPMENT.md](REQUEST-EQUIPMENT.md).

## Data

No database changes.

## Tests

`LabTrack.Tests/StudentRulesTests.cs`: what each status means for the student (including exactly 9:00 PM being on time and overdue wording), the tabs (every request is in exactly one of Active, Returned, Not approved & cancelled), and search by BR number, laboratory, equipment or purpose. `NotificationRulesTests.cs` also checks the student Settings fields and that a student's notification opens the Student portal.
