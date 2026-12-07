using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LabTrack.Areas.Identity.Pages.Account;

/// <summary>LabTrack runs offline (no email), so a forgotten password is reset by the Admin.</summary>
[AllowAnonymous]
public class ForgotPasswordModel : PageModel
{
    public void OnGet() { }
}
