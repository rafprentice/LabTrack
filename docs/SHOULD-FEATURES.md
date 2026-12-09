# Add organization, privacy notice, borrow slip, "Something wrong?" and closed days

Five of the six **Should have** features. None of them changes how borrowing works; they make it easier to run.
The sixth, email copies of notifications through Gmail, was tried and then removed: the bell already tells people everything, and LabTrack doesn't need an outside account or password.

| Feature | Who | Where |
|---|---|---|
| [Add organization](#add-organization) | Admin | Users › **Add organization** |
| [Privacy notice and consent](#privacy-notice-data-privacy-act-of-2012) | Everyone | `/Home/Privacy`, Register, first log-in |
| [Printable borrow slip](#printable-borrow-slip) | Students, labs | A request's page › **Print slip** |
| ["Something wrong?"](#something-wrong-report-a-problem) | Students (labs see it) | A borrowed request's page |
| [Closed days](#closed-days) | Admin, organizations | Laboratories › **Closed days**; a lab's Edit page |

## Add organization

The Admin can create an organization's account instead of waiting for it to register: **Users › Add organization** (organization name, charter code, email, optional contact number; same checks as Register).

- The account is **active** right away (no approval needed). LabTrack makes a **temporary password**, e.g. `Kq7m-Xp4t-Wd9z!` (no 0/O or 1/l/I, so it's easy to read out). It's shown **once**, with a Copy button. Give it to the organization in person.
- At their first log-in they go to **Choose your password** (`/Settings/FirstLogin`) and can't open anything else until they pick their own and agree to the privacy notice.
- Then assign their laboratory in Equipment › Laboratories, as before.

**Reset password** (on an account's page) works the same way now: the new password is temporary, and the person chooses their own at their next log-in.

## Privacy notice (Data Privacy Act of 2012)

- `/Home/Privacy` (also linked from Register): who is responsible for the data, what LabTrack collects and why, who can see it, how long it's kept, how it's protected, the person's rights under Republic Act No. 10173, and how to contact the school or the National Privacy Commission.
- **Register** has a box with the main points and a required checkbox: "I have read the privacy notice and agree…". Without it the account isn't created.
- Accounts the Admin adds agree at their first log-in. The date of consent is saved (`PrivacyConsentAt`). Accounts made before this update have no date; they're asked only if the Admin resets their password.
- The school's name and contact email come from `appsettings.json` › `"Privacy"` (`SchoolName`, `ContactEmail`; now "UC Main Campus" and `ucmaincampus@uc.edu`, temporary). The school's Data Protection Officer should check the wording before real use.

## Printable borrow slip

For labs that want paper. **Print slip** on a request's page once it's **approved** (also borrowed and returned ones):

| Copy | URL | Pick-up code |
|---|---|---|
| Borrower's copy | `/Student/Requests/12/Slip` | shown while it can still be used (approved, not yet picked up) |
| Laboratory copy | `/BorrowRequests/Slip/12` | never |

![Borrow slip](screenshots/borrow-slip.png)

One A4 page: the school, reference and status, borrower (name, Student ID or charter code, course, email, phone), laboratory and room, the dates (requested, borrow date, approved by, picked up, **return by**, returned), the items with quantities and a **Checked** box (plus back / damaged / missing once something came back), purpose, any reported problems, the rules, and **Released by / Received by / Returned to** signature lines.

**Print or save as PDF** opens the browser's print window. Choose your printer, or **Save as PDF** to get the PDF (the file name is e.g. `LabTrack-BR-00012`). No PDF library is needed.

## "Something wrong?" (report a problem)

While a student has the items (**Borrowed**, also when overdue), the request's page has **Something wrong?**: choose the item (or "Not sure / more than one"), say what's wrong (5–300 characters, e.g. "The probe is loose"), **Tell the lab**.

- The lab (its organization, or the Admin for labs without one) gets a **Problem reported on BR-…** notification.
- The lab's request page shows the reports in an amber box above **Record the return**, so they check that item when it comes back. Today shows a **problem reported** chip on the card.
- Both histories show "Problem reported", and the slip lists them.
- Up to 5 reports per request. After the items are returned, the form goes away (the reports stay).

![Problem reported](screenshots/problem-reported.png)

## Closed days

Students can't request equipment from a laboratory on a day it's closed. The request page shows the lab as **Closed today · reason**, and sending is blocked with the reason.

| Kind | Set by | Where |
|---|---|---|
| **Every week** (e.g. Sundays) | the lab's organization, or the Admin | the lab's **Edit** page › "Closed for borrowing every" checkboxes |
| **School holiday** (every lab) | the Admin | Laboratories › **Closed days** |
| **One lab's closed date** (e.g. inventory count) | the lab's organization, or the Admin | Laboratories › **Closed days** |

![Closed days](screenshots/closed-days.png)

- A date can be today (a lab can close suddenly) up to a year ahead, with a reason (up to 100 characters). The same date can't be added twice.
- Past dates can't be removed (they stay in the record). Organizations see school holidays but can't remove them.
- The Laboratories page shows each lab's weekly closed days. Today tells the lab "Physics Laboratory is closed today (reason)".
- Requests already approved for that day stay as they are. Adding a school holiday or a lab's closed date alerts the Admins.

## Data (migration `AddShouldHaveFeatures`)

| Table | New |
|---|---|
| `AspNetUsers` | `PrivacyConsentAt` (when they agreed; empty for older accounts), `MustChangePassword` (temporary password from the Admin; false by default) |
| `Laboratories` | `ClosedWeekdays` (0 = open every day; one bit per weekday) |
| `ClosedDays` (new) | `LaboratoryId` (empty = school holiday), `Date`, `Reason`, `CreatedAt` |
| `ProblemReports` (new) | `BorrowRequestId`, `EquipmentId` (optional), `ReportedById`, `Message`, `CreatedAt` |

Existing data needs nothing.

## Code

| Part | Files |
|---|---|
| Add organization, first log-in | `UserAdminService.AddOrganizationAsync`, `TemporaryPassword`, `MustChangePasswordMiddleware`, `AccountSettingsService.FinishFirstLoginAsync`, `Views/Users/AddOrganization`, `Views/Settings/FirstLogin` |
| Privacy | `PrivacyOptions`, `Views/Home/Privacy`, Register |
| Slip | `BorrowSlipRules`, `Views/Shared/BorrowSlip.cshtml` |
| Problems | `ProblemRules`, `BorrowingWorkflow.ReportProblemAsync`, `Models/ProblemReport` |
| Closed days | `LabCalendarRules`, `LabCalendarService`, `Models/ClosedDay`, `Views/Laboratories/ClosedDays` |

## Tests

`LabTrack.Tests/ShouldFeatureRulesTests.cs`: weekly closed days, which closed reason wins (school holiday, lab date, weekday), adding a closed date (past, too far, duplicate, reason), the temporary password (rules, readable letters, random), when a problem can be reported and its checks, and when a slip can be printed and when it shows the code.
