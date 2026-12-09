using System.Security.Claims;
using LabTrack.Data;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Accounts;

/// <summary>
/// Accounts the Admin created (or whose password the Admin reset) have a temporary password:
/// until they choose their own on /Settings/FirstLogin, every page sends them there.
/// Log out, the privacy notice and the site's files still work.
/// </summary>
public sealed class MustChangePasswordMiddleware
{
    public const string FirstLoginPath = "/Settings/FirstLogin";

    private static readonly string[] AllowedPrefixes =
        [
            FirstLoginPath, "/Identity/Account/Logout", "/Identity/Account/AccessDenied", "/Home/Privacy", "/Home/Error",
            "/css/", "/js/", "/lib/", "/images/", "/uploads/", "/favicon", "/_content/", "/_framework/"
        ];

    private readonly RequestDelegate _next;

    public MustChangePasswordMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ApplicationDbContext db)
    {
        var path = context.Request.Path.Value ?? "/";
        if (context.User.Identity?.IsAuthenticated == true
            && !AllowedPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase))
            && context.User.FindFirstValue(ClaimTypes.NameIdentifier) is string userId
            && await db.Users.Where(u => u.Id == userId).Select(u => u.MustChangePassword).FirstOrDefaultAsync(context.RequestAborted))
        {
            if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
                context.Response.Redirect(FirstLoginPath);
            else
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        await _next(context);
    }
}
