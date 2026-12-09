using LabTrack.Data;
using LabTrack.Models;
using LabTrack.Services;
using LabTrack.Services.Accounts;
using LabTrack.Services.Admin;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Email;
using LabTrack.Services.Inventory;
using LabTrack.Services.Notifications;
using LabTrack.Services.Reports;
using LabTrack.Services.Students;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- Database (SQLite file: LabTrack/app.db) ----------
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// ---------- ASP.NET Core Identity with roles (Admin, Organization, Student) ----------
builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
    {
        // Only Active accounts may log in (see AccountStateConfirmation): students right after
        // signing up, organizations once the Admin approves them. No email confirmation (offline app).
        options.SignIn.RequireConfirmedAccount = true;
        options.Password.RequiredLength = 8;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();
builder.Services.AddScoped<IUserConfirmation<ApplicationUser>, AccountStateConfirmation>();

// A deactivated account is logged out within a minute (its security stamp is checked every minute).
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.AddControllersWithViews();

// ---------- LabTrack services ----------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IUserDirectory, UserDirectory>();
builder.Services.AddScoped<IPhotoStorage, LocalPhotoStorage>();
builder.Services.AddScoped<ILaboratoryService, LaboratoryService>();
builder.Services.AddScoped<ILabCalendarService, LabCalendarService>(); // school holidays and lab closed days
builder.Services.AddScoped<IEquipmentService, EquipmentService>();
builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();

// ---------- Accounts: Register page and the Admin's Users pages ----------
builder.Services.AddScoped<IAccountRegistration, AccountRegistration>();
builder.Services.AddScoped<IUserAdminService, UserAdminService>();
// Who is responsible for the personal data (privacy notice, Register): appsettings.json "Privacy"
builder.Services.Configure<PrivacyOptions>(builder.Configuration.GetSection(PrivacyOptions.Section));

// ---------- Borrowing: same-day, return by 9:00 PM (change in appsettings.json "Borrowing") ----------
builder.Services.Configure<BorrowingOptions>(builder.Configuration.GetSection(BorrowingOptions.Section));
builder.Services.AddScoped<IBorrowRequestService, BorrowRequestService>();
builder.Services.AddScoped<IReturnsService, ReturnsService>();
builder.Services.AddScoped<IBorrowNotifier, BorrowNotifier>();
builder.Services.AddHostedService<BorrowReminderService>(); // checks every minute for 8 PM reminders and 9 PM overdue notices

// ---------- Reports & Analytics: CSV / PDF reports, Report History, Activity Log ----------
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IActivityLogService, ActivityLogService>();

// ---------- Notifications (bell) and Settings ----------
builder.Services.AddHttpContextAccessor(); // Admin alerts know who did the change
builder.Services.AddScoped<IAdminAlerts, AdminAlerts>();
builder.Services.AddScoped<INotificationCenter, NotificationCenter>();
builder.Services.AddScoped<IAccountSettingsService, AccountSettingsService>();

// ---------- Student portal (dashboard, my requests) ----------
builder.Services.AddScoped<IStudentPortalService, StudentPortalService>();

// ---------- Request Equipment (students) and the laboratory's Approve / Reject / Picked up / Returned ----------
builder.Services.AddScoped<IBorrowingWorkflow, BorrowingWorkflow>();

// ---------- Email copies of important notifications (Gmail). Off until set up: docs/SHOULD-FEATURES.md ----------
// appsettings.json "Email" has the settings; the Gmail address and App Password go in dotnet user-secrets.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.Section));
builder.Services.AddSingleton<IEmailQueue, EmailQueue>();
builder.Services.AddSingleton<EmailStatus>();
builder.Services.AddSingleton<IMailTransport, SmtpMailTransport>();
builder.Services.AddScoped<INotificationMailer, NotificationMailer>();
builder.Services.AddHostedService<EmailSenderService>(); // sends the queued emails in the background

var app = builder.Build();

// ---------- Create/upgrade the database, then add roles + default admin ----------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(scope.ServiceProvider);

    // Demo accounts, labs, equipment and borrow requests: Development only, and only when turned on
    // with  scripts\run.ps1 -Demo  (it sets SeedDemoData=true). Loads once.
    if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("SeedDemoData"))
    {
        await DemoDataSeeder.SeedAsync(scope.ServiceProvider);
    }
}

// ---------- HTTP pipeline ----------
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<MustChangePasswordMiddleware>(); // a temporary password from the Admin must be changed first

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();
