# Admin Dashboard – how it works

URL: **`/Admin/Dashboard`** (role **Admin** only). Admins are redirected here after logging in.

## Files

| File | Purpose |
|---|---|
| `Controllers/AdminController.cs` | Dashboard page, Export Summary (CSV), Approve/Reject account (POST + anti-forgery) |
| `Controllers/Api/AdminDashboardApiController.cs` | `GET /api/admin/dashboard/borrow-trend?year=2026` → JSON for the chart |
| `Services/Admin/IAdminDashboardService.cs` | The contract: all dashboard logic goes behind this interface |
| `Services/Admin/ZeroStateAdminDashboardService.cs` | **Temporary** implementation: zeros and empty lists until the EF Core version exists |
| `Services/Admin/DashboardCsvExporter.cs` | Builds the Export Summary CSV |
| `ViewModels/Admin/*.cs`, `ViewModels/Shared/*.cs` | Data passed to the view (all default to 0 / empty) |
| `Views/Shared/_AdminLayout.cshtml` | Blue sidebar + top bar shared by admin pages |
| `Views/Admin/Dashboard.cshtml` | The dashboard |
| `wwwroot/js/admin-dashboard.js` | Year dropdown (calls the API), bar click, search, reject confirmation |
| `Helpers/DisplayFormat.cs`, `Helpers/LocalTime.cs`, `Helpers/Icons.cs` | Formatting, Philippine time (UTC+8), inline SVG icons |

## What each section shows

| Section | ViewModel property | Empty database |
|---|---|---|
| Profile block | `UserDisplayName`, `UserRoleLabel`, `UserAvatarUrl` (the bell has its own count, see [NOTIFICATIONS-SETTINGS.md](NOTIFICATIONS-SETTINGS.md)) | "Admin / Administrator", no red number |
| Greeting | `Now` + `UserFirstName` | "Good evening, Admin!" (changes with time of day) |
| Total Equipment | `TotalEquipment`, `EquipmentGrowthPercent` | `0 items`, `+0%` |
| Currently Borrowed | `CurrentlyBorrowed`, `DueToday` | `0 items out`, `0 due today` |
| Pending Requests | `PendingRequests` | `0`, **All clear** (shows **Needs review** when > 0) |
| Overdue Returns | `OverdueReturns`, `DueThisWeek` | `0 overdue`, `0 due this week` |
| Chart | `BorrowTrend` (12 counts), `AvailableYears` | 12 flat baseline bars, "Peak Month: —" |
| Recent Activity | `RecentActivity` | "No recent activity yet." |
| Recent Borrow Requests | `BorrowRequests` (paged), `BorrowFilter` | empty message, "Showing 0 of 0", "Page 1 of 1" |
| Recent Registrations | `Registrations` (paged), `RegistrationFilter` | empty message, "Showing 0 of 0", "Page 1 of 1" |

## Next step: connect it to the database

Once the entities exist (Equipment, Laboratory/Organization, BorrowRequest, BorrowRequestItem, ActivityLog, …),
write `Services/Admin/AdminDashboardService.cs` that implements `IAdminDashboardService` with EF Core queries,
then change one line in `Program.cs`:

```csharp
builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();
```

## Course requirements this page helps cover

- Web API consumed by the front-end (chart year → `fetch` → JSON)
- Dashboard with totals and chart + exportable report (CSV)
- Filter and pagination (both tables)
- Anti-forgery tokens (Approve/Reject, Log out) and `[Authorize(Roles = "Admin")]`
- Thin controllers, dependency injection, ViewModels, unit-tested logic (`LabTrack.Tests`)
