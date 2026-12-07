using System.Diagnostics;
using LabTrack.Data;
using Microsoft.AspNetCore.Mvc;
using LabTrack.Models;

namespace LabTrack.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        // Admins land on their dashboard after logging in.
        if (User.IsInRole(DbSeeder.AdminRole))
        {
            return RedirectToAction("Dashboard", "Admin");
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
