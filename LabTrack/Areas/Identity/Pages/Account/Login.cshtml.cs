using System.ComponentModel.DataAnnotations;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LabTrack.Areas.Identity.Pages.Account;

/// <summary>
/// LabTrack's Log In page (replaces the default ASP.NET Core Identity page).
/// Pending, rejected and deactivated accounts are told why they can't log in,
/// but only after the correct password is entered.
/// </summary>
[AllowAnonymous]
public class LoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<LoginModel> _logger;

    public LoginModel(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, ILogger<LoginModel> logger)
    {
        _signIn = signIn;
        _users = users;
        _logger = logger;
    }

    [BindProperty]
    public LoginInput Input { get; set; } = new();

    public string? ReturnUrl { get; set; }

    /// <summary>One-time note, e.g. "You've been logged out."</summary>
    [TempData]
    public string? StatusMessage { get; set; }

    /// <summary>Why the account can't log in (pending, rejected, deactivated).</summary>
    public string? BlockedMessage { get; set; }
    public AccountState? BlockedState { get; set; }

    public class LoginInput
    {
        [Required(ErrorMessage = "Enter your email address.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter your password.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Password { get; set; } = string.Empty;

        [Display(Name = "Remember me")]
        public bool RememberMe { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(string? returnUrl = null)
    {
        if (_signIn.IsSignedIn(User))
            return LocalRedirect(SafeReturnUrl(returnUrl));

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme); // clear any half-finished external login
        ReturnUrl = returnUrl;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        ReturnUrl = returnUrl;
        if (!ModelState.IsValid)
            return Page();

        var email = Input.Email.Trim();
        var result = await _signIn.PasswordSignInAsync(email, Input.Password, Input.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            _logger.LogInformation("User {Email} logged in.", email);
            return LocalRedirect(SafeReturnUrl(returnUrl));
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Too many wrong passwords. Try again in 5 minutes, or ask the Admin to reset your password.");
            return Page();
        }

        if (result.IsNotAllowed)
        {
            // Explain only to someone who knows the password.
            var user = await _users.FindByEmailAsync(email);
            if (user is not null && await _users.CheckPasswordAsync(user, Input.Password))
            {
                BlockedState = user.Status;
                BlockedMessage = AccountRules.SignInBlockedMessage(user.Status, user.StatusNote) ?? "This account can't log in yet.";
                return Page();
            }
        }

        ModelState.AddModelError(string.Empty, "Wrong email or password.");
        return Page();
    }

    private string SafeReturnUrl(string? url) =>
        !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : Url.Content("~/");
}
