using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LabTrack.Areas.Identity.Pages.Account;

/// <summary>Shown when a logged-in account opens a page its role can't use.</summary>
[AllowAnonymous]
public class AccessDeniedModel : PageModel
{
    public void OnGet() { }
}
