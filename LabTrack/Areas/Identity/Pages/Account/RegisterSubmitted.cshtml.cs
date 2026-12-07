using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LabTrack.Areas.Identity.Pages.Account;

/// <summary>Shown after an organization registers: the account waits for the Admin's approval.</summary>
[AllowAnonymous]
public class RegisterSubmittedModel : PageModel
{
    public string? OrganizationName { get; private set; }

    public void OnGet() => OrganizationName = TempData["RegisteredOrganization"] as string;
}
