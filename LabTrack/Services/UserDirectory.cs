using System.Security.Claims;
using LabTrack.Data;
using LabTrack.Models;
using Microsoft.AspNetCore.Identity;

namespace LabTrack.Services;

public sealed record OrganizationOption(string Id, string Name);

/// <summary>Looks up user names and organization accounts.</summary>
public interface IUserDirectory
{
    /// <summary>The name to show for the logged-in user (display name, else email).</summary>
    Task<string> GetDisplayNameAsync(ClaimsPrincipal user);

    /// <summary>All accounts in the Organization role, sorted by name.</summary>
    Task<IReadOnlyList<OrganizationOption>> GetOrganizationsAsync();
}

public class UserDirectory : IUserDirectory
{
    private readonly UserManager<ApplicationUser> _users;

    public UserDirectory(UserManager<ApplicationUser> users)
    {
        _users = users;
    }

    public async Task<string> GetDisplayNameAsync(ClaimsPrincipal user)
    {
        var account = await _users.GetUserAsync(user);
        if (account is null) return user.Identity?.Name ?? "User";
        return NameOf(account);
    }

    public async Task<IReadOnlyList<OrganizationOption>> GetOrganizationsAsync()
    {
        var orgs = await _users.GetUsersInRoleAsync(DbSeeder.OrganizationRole);
        return orgs
            .Select(o => new OrganizationOption(o.Id, NameOf(o)))
            .OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string NameOf(ApplicationUser user) =>
        !string.IsNullOrWhiteSpace(user.DisplayName) ? user.DisplayName
        : user.Email ?? user.UserName ?? "User";
}
