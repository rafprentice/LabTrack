# Email, Add organization, privacy notice, borrow slip, "Something wrong?" and closed days

The six **Should have** features. None of them changes how borrowing works; they make it easier to run.

| Feature | Who | Where |
|---|---|---|
| [Email copies of notifications](#email-gmail) | Students, organizations (Admin sets it up) | Their inbox; Admin: Settings › Email |
| [Add organization](#add-organization) | Admin | Users › **Add organization** |
| [Privacy notice and consent](#privacy-notice-data-privacy-act-of-2012) | Everyone | `/Home/Privacy`, Register, first log-in |
| [Printable borrow slip](#printable-borrow-slip) | Students, labs | A request's page › **Print slip** |
| ["Something wrong?"](#something-wrong-report-a-problem) | Students (labs see it) | A borrowed request's page |
| [Closed days](#closed-days) | Admin, organizations | Laboratories › **Closed days**; a lab's Edit page |

## Email (Gmail)

The bell still gets every notification. These ones are **also emailed** to the person:

| Email | Sent to | When |
|---|---|---|
| Request approved (with the **pick-up code**) | the borrower | the lab approves |
| Request not approved (with the reason) | the borrower | the lab rejects |
| Request cancelled by the lab (with the reason) | the borrower | the lab cancels an approval |
| Request expired | the borrower | nobody picked it up by 9:00 PM |
| Return by 9:00 PM today | the borrower | 8:00 PM reminder |
| Your borrowed items are overdue | the borrower | after 9:00 PM |
| Your organization account was approved | the organization | the Admin approves it |

![Email](screenshots/email.png)

Each email has the same words as the notification, an **Open in LabTrack** button (to `SiteUrl`) and, for approvals, the pick-up code in a box. Addresses that can't receive mail are skipped: the demo accounts (`@labtrack.local`), `example.com` and similar test domains.

Emails go out **in the background** (`EmailSenderService`), so a slow mail server never slows a page. A failed email is tried again after 10 seconds and 1 minute; after that it's logged and shown in Settings. Email problems never undo what someone did (the approval still happens).

### Turning it on (once per computer)

Email is **off** until you do this. The Gmail password must **never** go in `appsettings.json` or GitHub, so it goes in .NET **user secrets** (stored in your Windows user profile, outside the repository).

1. Use a Gmail account for the lab system (a new one is best, e.g. `uc.labtrack@gmail.com`).
2. Turn on **2-Step Verification** for it: Google Account › Security.
3. Make an **App Password**: Google Account › Security › 2-Step Verification › **App passwords** (or go to `myaccount.google.com/apppasswords`). Name it `LabTrack`. Google shows 16 letters, e.g. `abcd efgh ijkl mnop`. Copy them.
4. In the VS Code terminal, in your LabTrack folder, run the setup script. It asks for the Gmail address and the App Password (typed hidden) and saves them in your user secrets:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\setup-email.ps1
```

5. Run the app, log in as the Admin, open **Settings**. The **Email** card says **On**. Type your own address in **Send a test email to** and press **Send test email**. The result shows at the top of the page.

To turn it off again: `powershell -ExecutionPolicy Bypass -File .\scripts\setup-email.ps1 -Off` (macOS / Linux: `bash scripts/setup-email.sh`, `--off`). To see what's saved: `dotnet user-secrets list --project LabTrack`.

Without the script, the same thing is three commands. The script is safer because typed commands are kept in the terminal history, password included:

```powershell
dotnet user-secrets set "Email:UserName" "uc.labtrack@gmail.com" --project LabTrack
dotnet user-secrets set "Email:Password" "abcdefghijklmnop" --project LabTrack
dotnet user-secrets set "Email:Enabled" "true" --project LabTrack
```

User secrets only work in Development (that's how `scripts\run.ps1` runs the app). Each groupmate who wants emails on their computer sets them up on that computer.

### Settings (`appsettings.json` › `"Email"`)

| Setting | Default | |
|---|---|---|
| `Enabled` | `false` | `true` in user secrets turns emails on |
| `Host`, `Port`, `UseSsl` | `smtp.gmail.com`, `587`, `true` | Gmail with STARTTLS |
| `UserName`, `Password` | (user secrets) | the Gmail address and the App Password |
| `FromAddress` | empty = `UserName` | Gmail sends from the account anyway |
| `FromName` | `LabTrack` | |
| `SiteUrl` | `http://localhost:5236` | for the **Open in LabTrack** button. `localhost` only opens on the computer running LabTrack; when it runs on a server, put that address here. Empty = no button |

### If the test email fails

| Message | Fix |
|---|---|
| Gmail refused the user name or password | Use the **App Password**, not the normal Gmail password; 2-Step Verification must be on; check `Email:UserName` |
| Email is on, but Email:UserName or Email:Password is missing | Run `scripts\setup-email.ps1` again, from the LabTrack folder |
| Couldn't reach the mail server / did not answer in time | Internet connection; some school networks block port 587 (try a phone hotspot) |
| Gmail's daily sending limit was reached | About 500 emails a day for a normal Gmail account; it works again the next day |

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

Existing data needs nothing. Nothing about email is stored in the database.

## Code

| Part | Files |
|---|---|
| Email | `Services/Email/` (`EmailOptions`, `EmailRules`, `EmailTemplate`, `EmailQueue`, `MailTransport` using the built-in `System.Net.Mail`, `EmailSenderService`, `NotificationMailer`); hooks in `BorrowingWorkflow`, `BorrowNotifier`, `UserAdminService` |
| Add organization, first log-in | `UserAdminService.AddOrganizationAsync`, `TemporaryPassword`, `MustChangePasswordMiddleware`, `AccountSettingsService.FinishFirstLoginAsync`, `Views/Users/AddOrganization`, `Views/Settings/FirstLogin` |
| Privacy | `PrivacyOptions`, `Views/Home/Privacy`, Register |
| Slip | `BorrowSlipRules`, `Views/Shared/BorrowSlip.cshtml` |
| Problems | `ProblemRules`, `BorrowingWorkflow.ReportProblemAsync`, `Models/ProblemReport` |
| Closed days | `LabCalendarRules`, `LabCalendarService`, `Models/ClosedDay`, `Views/Laboratories/ClosedDays` |

## Tests

`LabTrack.Tests/ShouldFeatureRulesTests.cs`: weekly closed days, which closed reason wins (school holiday, lab date, weekday), adding a closed date (past, too far, duplicate, reason), the temporary password (rules, readable letters, random), when a problem can be reported and its checks, when a slip can be printed and when it shows the code, which addresses get email, the email settings check, safe links, Gmail error messages, and the email text (subject, greeting, code, link, HTML encoding).
