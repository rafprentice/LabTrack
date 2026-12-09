# Users, Log In and Register

## Signing up (Register page)

People create their own accounts at **Register** (`/Identity/Account/Register`). The Admin can also **add an organization** (below).

| Account type | Asked for | Can log in |
|---|---|---|
| **Student** | first and last name, 8-digit Student ID, course / program, year level (1st–5th), birthday (the age is worked out from it), address, contact number | right away |
| **Organization** | organization name, charter code (e.g. `ORG-41`), contact number (optional) | after the **Admin approves** it |

Everyone also gives an email and a password (8+ characters with upper and lower case letters, a number and a symbol)
and agrees to return borrowed items by 9:00 PM on the borrow date, and to the **privacy notice** (`/Home/Privacy`, Data Privacy Act of 2012;
see [SHOULD-FEATURES.md](SHOULD-FEATURES.md#privacy-notice-data-privacy-act-of-2012)).

Checks: Student ID format (`26857575`), Philippine mobile number (`0917 123 4567`, `+63 917 123 4567` and similar are
accepted and saved as `09171234567`), age 15–100, and no two accounts with the same email, Student ID, charter code or
organization name.

## Logging in

| Account state | What happens at Log In |
|---|---|
| Active | logs in (Admin → Dashboard, Organization → Equipment, Student → Student dashboard, see [STUDENT-PORTAL.md](STUDENT-PORTAL.md)) |
| Pending (organization) | "Your organization account is waiting for the Admin's approval." |
| Rejected | "Your registration was not approved." + the Admin's reason |
| Deactivated | "This account has been deactivated." + the Admin's reason |
| Temporary password (from **Add organization** or **Reset password**) | logs in, then must choose a new password at **Choose your password** (`/Settings/FirstLogin`) before opening anything else |

The reason is shown only after the correct password, so nobody can check someone else's account this way.
Five wrong passwords lock the account for 5 minutes. **Forgot password?** explains that the Admin resets it
(LabTrack doesn't send password-reset emails).

How it works: `Program.cs` keeps `SignIn.RequireConfirmedAccount = true` and registers `AccountStateConfirmation`,
which tells ASP.NET Core Identity that only **Active** accounts may log in.

## Users page (Admin)

`/Users` (sidebar **Users**, or **Manage Users** on the dashboard).

- Cards: total users (new this month), active accounts, pending registrations, inactive accounts (deactivated + rejected)
- Tabs: All, Students, Organizations, Admins · search (name, email, Student ID, charter code, course, phone) ·
  status filter · sort (newest, oldest, name) · 10 per page · **Export CSV**
- Details page: profile, account status and history, borrowing summary and latest requests, laboratories (organizations)

| Action | Who it applies to | Result |
|---|---|---|
| **Approve** | pending or rejected organizations | can log in; gets a notification. Then assign its lab in Equipment → Laboratories |
| **Reject** (with optional reason) | pending organizations | can't log in; sees the reason. Can still be approved later |
| **Edit** | students and organizations | same checks as Register; the email and account type can't be changed here |
| **Deactivate** (with optional reason) | active students and organizations (not yourself, not admins) | logged out within a minute, can't log in; history is kept. Warns if items are still out or the org manages a lab |
| **Reactivate** | deactivated accounts | can log in again |
| **Add organization** (Users page) | new organizations | active right away, with a temporary password shown once; they choose their own at first log-in. See [SHOULD-FEATURES.md](SHOULD-FEATURES.md#add-organization) |
| **Reset password** | students and organizations | sets a temporary password to give in person (they choose their own at their next log-in); logs out old sessions and unlocks a locked account |

The dashboard's **Recent Registrations** shows pending organizations first, with Approve / Reject.
The laboratory form's **Managed by** list shows only approved organizations (plus a lab's current one).

## Data

Migration `AddUserProfiles` adds columns to `AspNetUsers`:
`FirstName`, `LastName`, `Course`, `YearLevel`, `BirthDate`, `Address`, `Status`, `StatusNote`, `StatusChangedAt`, `RegisteredAt`.
The contact number uses Identity's own `PhoneNumber` column. `Status` is a number and **0 = Active**, so every account
that existed before the update (the Admin, demo accounts) can still log in.

## Demo data

`run.ps1 -Demo` (once) fills in the demo students' details and adds:

| Account (password `Demo@12345`) | State |
|---|---|
| chess.club@labtrack.local, astronomy.society@labtrack.local | Pending (waiting for approval) |
| gaming.guild@labtrack.local | Rejected |
| paolo.mendoza@labtrack.local | Deactivated |
| bea.villanueva@labtrack.local | Active student who just signed up |

If you already loaded the demo data before, running `-Demo` again adds only these.

## Tests

`LabTrack.Tests/AccountRulesTests.cs`: age (birthdays, leap days), year levels, phone numbers, charter codes, required
fields per account type, cleaning up names, who can be approved / rejected / deactivated / reactivated, log-in messages,
links that keep filters, and the list subtitles.
