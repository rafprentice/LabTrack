# Notifications & Settings

## The bell

The bell in the top bar of every Admin, Organization and Student page shows how many notifications are unread. Click it to open the latest 8:

![Notification bell](screenshots/notifications-bell.png)

- Click a notification to open the page it is about (an account, an equipment item, a laboratory, a borrow request). It is marked as read.
- **Mark all as read** clears the red number without leaving the page.
- **View all notifications** opens `/Notifications`: every notification with **All / Unread** tabs and pages of 15.
- The number refreshes every minute while the page is open, and every time the bell is opened.
- Click outside the dropdown or press **Esc** to close it.

![Notifications page](screenshots/notifications.png)

### What notifies the Admin

Every Admin gets these, except the Admin who did it (with one Admin, your own actions don't notify you).

| Notification | When | Opens |
|---|---|---|
| Organization waiting for approval | an organization signs up | the account in Users |
| New student account | a student signs up | the account in Users |
| Account approved / rejected / deactivated / reactivated | an Admin changes an account's status (with the reason, if given) | the account |
| Account details changed | an Admin edits an account, or an organization changes its own name, email or contact number in Settings (what changed is listed) | the account |
| Password reset | an Admin sets a new password for someone | the account |
| Equipment added / updated / deleted | anyone adds, edits or deletes equipment; edits list what changed, e.g. "quantity 3 → 5, condition Good → Needs Repair" | the equipment (nothing for deleted) |
| Laboratory added / updated / deleted | anyone adds, edits or deletes a laboratory | the laboratory's equipment (nothing for deleted) |
| Reminder sent for BR-… | a laboratory sends an overdue borrower a reminder from Returns & Overdue | the borrow request |

Approving and rejecting **borrow requests** will notify the Admin too once the laboratory (Organization) pages add those buttons.

### What notifies an Organization

Unchanged: the overdue notice for items in its laboratories, reminders the Admin sent for them, and account updates (e.g. "Your organization account was approved"). Also **Problem reported on BR-…** when a borrower uses "Something wrong?" ([SHOULD-FEATURES.md](SHOULD-FEATURES.md#something-wrong-report-a-problem)).

### What notifies a Student

Unchanged: "return by 9:00 PM" when items are picked up, the 8:00 PM reminder, the overdue notice, reminders sent by the laboratory or the Admin, and request updates. Opening one goes to the request in the Student portal (see [STUDENT-PORTAL.md](STUDENT-PORTAL.md)).

## Settings

Page: **Settings** in the sidebar (`/Settings`), or click your name in the top bar. **Profile** was removed from the sidebar.

![Settings](screenshots/settings.png)

| Part | Admin | Organization | Student |
|---|---|---|---|
| Name | Display name | Organization name (must not match another organization) | Shown; only the Admin can correct it (with the Student ID and birthday) |
| Course, year level, address | — | — | Required |
| Email (used to log in) | Shown, can't be changed: it comes from configuration (`SeedAdmin:Email`); if it changed, LabTrack would create the default Admin again at the next start | Can be changed; needs the current password, and must not be used by another account | same as Organization |
| Contact number | Optional | Optional | Required |
| Change password | Current password, new password (8+ characters with upper and lower case, a number and a symbol), confirm | same | same |
| Side cards | What the bell tells you; the borrowing rules (return deadline and reminder time from `appsettings.json`, read only) | What the bell tells you; your laboratories and charter code (managed by the Admin) | What the bell tells you; your Student ID, birthday and age |

The Admin also has an **Email** card (on / needs setup / off, how many were sent, the last problem, **Send test email**); everyone else sees which notifications are also emailed to them. See [SHOULD-FEATURES.md](SHOULD-FEATURES.md#email-gmail).

After a new email or password, other devices are logged out and this one stays logged in. Changes to an organization's or a student's details notify the Admin.

## Data

The migration `AddNotificationLinks` adds one column:

```
Notification.Link   (text, up to 300, nullable)   the page to open, e.g. "/Users/Details/abc"; null = the borrow request's page, if any
NotificationType    new values (stored as text): NewAccount, AccountChange, EquipmentChange, LaboratoryChange, ReminderSent
```

`run.ps1 -Demo` (once) fills the Admin's bell from what is already in the database: organizations waiting for approval, students who signed up in the last 2 weeks, and reminders the laboratories sent.

## Tests

`LabTrack.Tests/NotificationRulesTests.cs`: the "what changed" text, unit labels, cutting long text, links only to pages of LabTrack (never `https://…`, `//…` or `/\…`), every notification type has an icon, and the Settings checks (name, organization email, current password for a new email, Admin email not checked, contact number).
