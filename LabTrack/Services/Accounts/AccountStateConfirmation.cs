using LabTrack.Models;
using Microsoft.AspNetCore.Identity;

namespace LabTrack.Services.Accounts;

/// <summary>
/// Tells ASP.NET Core Identity which accounts may log in: only Active ones.
/// (Program.cs keeps SignIn.RequireConfirmedAccount = true, so Identity asks this class.)
/// Pending, rejected and deactivated accounts get SignInResult.NotAllowed; the Login page explains why.
/// LabTrack works offline, so there is no email confirmation step.
/// </summary>
public class AccountStateConfirmation : IUserConfirmation<ApplicationUser>
{
    public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
        Task.FromResult(user.Status == AccountState.Active);
}
