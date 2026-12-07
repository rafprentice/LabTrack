using System.Diagnostics;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services;
using LabTrack.Services.Accounts;
using LabTrack.Validation;
using LabTrack.ViewModels.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

public class HomeController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly TimeProvider _clock;

    public HomeController(UserManager<ApplicationUser> users, TimeProvider clock)
    {
        _users = users;
        _clock = clock;
    }

    public async Task<IActionResult> Index()
    {
        // Not logged in: go to Log In.
        if (User.Identity?.IsAuthenticated != true)
            return RedirectToPage("/Account/Login", new { area = "Identity" });

        // After logging in: Admins land on their dashboard, Organizations on their equipment.
        if (User.IsInRole(DbSeeder.AdminRole))
            return RedirectToAction("Dashboard", "Admin");
        if (User.IsInRole(DbSeeder.OrganizationRole))
            return RedirectToAction("Index", "Equipment");
        if (User.IsInRole(DbSeeder.StudentRole))
            return RedirectToAction("Index", "Student");

        // An account without a role: a simple page asking them to contact the Admin.
        var user = await _users.GetUserAsync(User);
        if (user is null)
            return RedirectToPage("/Account/Login", new { area = "Identity" });

        var name = UserDirectory.NameOf(user);
        var today = DateOnly.FromDateTime(LocalTime.Now(_clock));
        return View(new StudentHomeViewModel
        {
            Name = name,
            FirstName = user.FirstName ?? name.Split(' ')[0],
            IsStudent = User.IsInRole(DbSeeder.StudentRole),
            Email = user.Email,
            StudentId = user.StudentId,
            Course = user.Course,
            YearLevel = AccountRules.YearLevelLabel(user.YearLevel),
            Age = user.BirthDate is DateOnly b ? AccountRules.Age(b, today) : null,
            Phone = PhoneNumberFormat.Display(user.PhoneNumber)
        });
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
