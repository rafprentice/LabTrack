# LabTrack

**LabTrack** is a lab equipment borrowing system built for the Integrative Programming and Technologies final project.
Students and organizations request laboratory equipment, each laboratory (organization) approves requests for its own
equipment, and administrators manage user accounts and monitor activity across all labs.

## Team

| Member | Role |
|---|---|
| _First name_ Quia-ot | _Project Manager / Backend / Frontend / Database-QA_ |
| _First name_ Kemar | _…_ |
| _First name_ Bauzon | _…_ |

## User roles

| Role | Can do |
|---|---|
| **Admin** | Approve or reject new accounts, manage users, monitor all borrow requests, export reports |
| **Organization** (a lab) | Manage its lab's equipment, approve or reject borrow requests for that equipment, borrow from other labs |
| **Student** | Browse equipment, submit borrow requests, track returns |

**Student ID format:** 8 digits, the 2-digit year then 6 digits, for example `26857575`
(year 2026, number 857575). The rule lives in `LabTrack/Validation/StudentIdFormat.cs`.

## Technologies

- ASP.NET Core MVC (.NET 10 LTS), C#
- Entity Framework Core (Code-First, migrations) with SQLite
- ASP.NET Core Identity (roles: Admin, Organization, Student)
- Tailwind CSS v4 (pre-compiled; no internet needed to run), Razor views, JavaScript (fetch API)
- xUnit for unit tests
- Git and GitHub

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Git](https://git-scm.com/downloads)
- [VS Code](https://code.visualstudio.com/) with the **C# Dev Kit** extension (or Visual Studio 2022/2026)
- Node.js is **not** needed unless you change Tailwind classes (see below)

## Setup and run

```bash
git clone https://github.com/rafprentice/LabTrack.git
cd LabTrack
```

**Windows (PowerShell):**

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1
```

**macOS / Linux:**

```bash
./scripts/run.sh
```

The run script restores the tools, starts the app, and prints its address. On the first run the app:

1. creates the SQLite database `LabTrack/app.db` and applies all migrations,
2. creates the roles **Admin**, **Organization** and **Student**,
3. creates the default admin account (below).

Open `http://localhost:<port>/Admin/Dashboard` (the script prints the exact link). Stop the app with **Ctrl + C**.

### Run the unit tests

```bash
dotnet test
```

### Database migrations

The database is created automatically on startup. When you add or change an entity:

```bash
dotnet tool restore
dotnet ef migrations add <MigrationName> --project LabTrack --output-dir Data/Migrations
dotnet ef database update --project LabTrack
```

To start over with an empty database, stop the app and delete `LabTrack/app.db`.

## Default test accounts

| Role | Email | Password |
|---|---|---|
| Admin | `admin@labtrack.local` | `Admin@12345` |
| Organization | _to be added_ | |
| Student | _to be added_ | |

The admin password above is for local development only. To use a different one without committing it:

```bash
cd LabTrack
dotnet user-secrets set "SeedAdmin:Email" "you@example.com"
dotnet user-secrets set "SeedAdmin:Password" "YourStrongP@ss1"
```

## Changing the design (Tailwind CSS)

`LabTrack/wwwroot/css/labtrack.css` is already compiled and committed. Rebuild it only after adding new Tailwind classes:

```bash
cd LabTrack
npm install          # first time only (needs Node.js)
npm run css:build    # or: npm run css:watch while coding
```

## Screenshots

| Page | Screenshot |
|---|---|
| Admin Dashboard (empty database) | ![Admin Dashboard](docs/screenshots/admin-dashboard.png) |

## Project structure

```
LabTrack/                 ASP.NET Core MVC web app
  Controllers/            MVC controllers (+ Api/ for JSON endpoints)
  Data/                   DbContext, migrations, DbSeeder (roles + default admin)
  Helpers/                Formatting, Philippine time, SVG icons
  Services/               Business logic (keeps controllers thin)
  ViewModels/             Data passed to views
  Views/                  Razor views (Admin/, Shared/_AdminLayout.cshtml)
  Styles/app.css          Tailwind source
  wwwroot/                Compiled CSS, JS, fonts
LabTrack.Tests/           xUnit unit tests
scripts/                  run.ps1 (Windows), run.sh (macOS/Linux)
docs/                     Notes and screenshots
```

## Credits

- Icons: [Lucide](https://lucide.dev) (ISC License)
- Font: Plus Jakarta Sans via [Fontsource](https://fontsource.org) (SIL Open Font License 1.1)
- CSS framework: [Tailwind CSS](https://tailwindcss.com) (MIT License)
- Bootstrap and jQuery (from the ASP.NET Core template, used by the Identity pages)

## AI tools used

As the course requires, this section declares AI assistance:

- **Claude (Anthropic)** was used to generate the initial project setup scripts, the Admin Dashboard
  (view, ViewModels, controller, service interface, JSON API, Tailwind styles), the role/admin seeding,
  and the first unit tests. All members reviewed this code and can explain it.

## Demo data

Run once with demo accounts, laboratories, equipment and borrow requests (Development only):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\run.ps1 -Demo
```

| Role | Email | Password |
|---|---|---|
| Organization | physics.society@labtrack.local | Demo@12345 |
| Organization | robotics.club@labtrack.local | Demo@12345 |
| Student | juan.delacruz@labtrack.local (ID 26857575) | Demo@12345 |

Start over with only the demo data (stop the app first; your old database is kept in LabTrack/backups):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\reset-demo.ps1
```

More details: docs/BORROW-REQUESTS.md

## Modules

| Module | Notes |
|---|---|
| Admin Dashboard | [docs/ADMIN-DASHBOARD.md](docs/ADMIN-DASHBOARD.md) |
| Equipment & Laboratories | [docs/EQUIPMENT.md](docs/EQUIPMENT.md) |
| Borrow Requests | [docs/BORROW-REQUESTS.md](docs/BORROW-REQUESTS.md) |
| Returns & Overdue | [docs/RETURNS-OVERDUE.md](docs/RETURNS-OVERDUE.md) |
| Users, Log In, Register | [docs/USERS.md](docs/USERS.md) |
| Reports & Analytics | [docs/REPORTS.md](docs/REPORTS.md) |
| Notifications & Settings | [docs/NOTIFICATIONS-SETTINGS.md](docs/NOTIFICATIONS-SETTINGS.md) |
| Student Portal | [docs/STUDENT-PORTAL.md](docs/STUDENT-PORTAL.md) |
| Request Equipment & lab actions | [docs/REQUEST-EQUIPMENT.md](docs/REQUEST-EQUIPMENT.md) |
| Return checks, pick-up codes, Today | [docs/RETURN-CHECKS.md](docs/RETURN-CHECKS.md) |
| Add organization, privacy notice, borrow slip, problems, closed days | [docs/SHOULD-FEATURES.md](docs/SHOULD-FEATURES.md) |

![Returns & Overdue](docs/screenshots/returns-overdue.png)