using LabTrack.Helpers;
using LabTrack.Services.Accounts;
using LabTrack.Models;
using LabTrack.ViewModels.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LabTrack.Areas.Identity.Pages.Account;

/// <summary>
/// LabTrack's Register page (replaces the default ASP.NET Core Identity page).
/// Students can log in right away. Organizations wait for the Admin's approval.
/// </summary>
[AllowAnonymous]
public class RegisterModel : PageModel
{
    private readonly IAccountRegistration _registration;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly TimeProvider _clock;
    private readonly ILogger<RegisterModel> _logger;

    public RegisterModel(IAccountRegistration registration, SignInManager<ApplicationUser> signIn, TimeProvider clock, ILogger<RegisterModel> logger)
    {
        _registration = registration;
        _signIn = signIn;
        _clock = clock;
        _logger = logger;
    }

    [BindProperty]
    public RegisterInput Input { get; set; } = new();

    public string? ReturnUrl { get; set; }

    /// <summary>Today in the Philippines (latest allowed birthday; used for the age shown next to it).</summary>
    public DateOnly Today => DateOnly.FromDateTime(LocalTime.Now(_clock));

    public IActionResult OnGet(string? returnUrl = null, string? type = null)
    {
        if (_signIn.IsSignedIn(User))
            return LocalRedirect(Url.Content("~/"));

        ReturnUrl = returnUrl;
        Input.Kind = string.Equals(type, "organization", StringComparison.OrdinalIgnoreCase)
            ? AccountKind.Organization
            : AccountKind.Student;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;

        if (!ModelState.IsValid)
        {
            // Show every problem at once: email/password ones and the profile ones.
            AddErrors(AccountRules.ValidateProfile(Input, Today));
            if (!Input.AgreeToRules)
                AddErrors([new(nameof(Input.AgreeToRules), "Please agree to the borrowing rules.")]);
            if (!Input.AgreeToPrivacy)
                AddErrors([new(nameof(Input.AgreeToPrivacy), AccountRules.PrivacyConsentRequired)]);
            return Page();
        }

        var result = await _registration.RegisterAsync(Input);
        if (!result.Succeeded)
        {
            AddErrors(result.Errors);
            return Page();
        }

        var user = result.User!;
        _logger.LogInformation("New {Kind} account: {Email}", Input.Kind, user.Email);

        if (Input.Kind == AccountKind.Organization)
        {
            TempData["RegisteredOrganization"] = user.DisplayName;
            return RedirectToPage("./RegisterSubmitted");
        }

        await _signIn.SignInAsync(user, isPersistent: false);
        return LocalRedirect(!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/"));
    }

    private void AddErrors(IEnumerable<FieldError> errors)
    {
        foreach (var e in errors)
        {
            var key = string.IsNullOrEmpty(e.Field) ? string.Empty : $"{nameof(Input)}.{e.Field}";
            if (ModelState.TryGetValue(key, out var entry) && entry.Errors.Any(x => x.ErrorMessage == e.Message))
                continue; // already shown
            ModelState.AddModelError(key, e.Message);
        }
    }
}
