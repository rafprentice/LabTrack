using LabTrack.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LabTrack.Areas.Identity.Pages.Account;

/// <summary>Logs out (POST only, with the anti-forgery token) and goes back to Log In.</summary>
[AllowAnonymous]
public class LogoutModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;

    public LogoutModel(SignInManager<ApplicationUser> signIn) => _signIn = signIn;

    // Never log out on a plain link (GET), so other sites can't log people out.
    public IActionResult OnGet() => LocalRedirect(Url.Content("~/"));

    public async Task<IActionResult> OnPostAsync()
    {
        await _signIn.SignOutAsync();
        TempData["StatusMessage"] = "You've been logged out.";
        return RedirectToPage("./Login");
    }
}
