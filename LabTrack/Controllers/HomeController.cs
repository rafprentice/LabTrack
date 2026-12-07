using System.Diagnostics;
using LabTrack.Data;
using Microsoft.AspNetCore.Mvc;
using LabTrack.Models;

namespace LabTrack.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        // After logging in: Admins land on their dashboard, Organizations on their equipment.
        if (User.IsInRole(DbSeeder.AdminRole))
        {
            return RedirectToAction("Dashboard", "Admin");
        }
        if (User.IsInRole(DbSeeder.OrganizationRole))
        {
            return RedirectToAction("Index", "Equipment");
        }

        return View();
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
