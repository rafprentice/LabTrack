using System.Security.Claims;
using LabTrack.Data;

namespace LabTrack.Services;

/// <summary>
/// Who is asking, for permission checks in services.
/// Admins see everything; an Organization sees only its own laboratories.
/// </summary>
public sealed record UserScope(string UserId, bool IsAdmin)
{
    public static UserScope From(ClaimsPrincipal user) => new(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
        user.IsInRole(DbSeeder.AdminRole));
}

/// <summary>Outcome of a create/update/delete.</summary>
public sealed class ServiceResult
{
    public bool Succeeded { get; private init; }
    public bool NotFound { get; private init; }
    public int? Id { get; private init; }

    /// <summary>Field name -> message ("" = whole form).</summary>
    public Dictionary<string, string> Errors { get; } = new();

    public static ServiceResult Ok(int? id = null) => new() { Succeeded = true, Id = id };
    public static ServiceResult Missing() => new() { NotFound = true };

    public static ServiceResult Fail(string field, string message)
    {
        var r = new ServiceResult();
        r.Errors[field] = message;
        return r;
    }
}
