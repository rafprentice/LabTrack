using LabTrack.Data;
using LabTrack.Services;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.ViewComponents;

/// <summary>The bell in the top bar of the portal pages: unread count and a dropdown of the latest.</summary>
public class NotificationBellViewComponent : ViewComponent
{
    private readonly INotificationCenter _center;

    public NotificationBellViewComponent(INotificationCenter center)
    {
        _center = center;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserScope.From(UserClaimsPrincipal).UserId;
        var model = string.IsNullOrEmpty(userId)
            ? new NotificationBellViewModel()
            : await _center.GetBellAsync(userId, UserClaimsPrincipal.IsInRole(DbSeeder.StudentRole), ct: HttpContext.RequestAborted);
        return View(model);
    }
}
