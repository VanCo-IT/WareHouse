using System.Security.Claims;
using CommercialWms.Api.Contracts.Notifications;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationSummaryResponse>> GetNotifications(
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var notifications = dbContext.WmsNotifications.AsNoTracking()
            .Where(item => item.UserId == userId);
        var unreadCount = await notifications.CountAsync(item => item.ReadAt == null, cancellationToken);
        if (unreadOnly)
        {
            notifications = notifications.Where(item => item.ReadAt == null);
        }

        var items = await notifications
            .OrderByDescending(item => item.CreatedAt)
            .Take(100)
            .Select(item => new NotificationResponse(
                item.NotificationId,
                item.RequestId,
                item.Title,
                item.Message,
                item.Link,
                item.CreatedAt,
                item.ReadAt))
            .ToListAsync(cancellationToken);
        return Ok(new NotificationSummaryResponse(unreadCount, items));
    }

    [HttpPut("{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var notification = await dbContext.WmsNotifications
            .SingleOrDefaultAsync(
                item => item.NotificationId == id && item.UserId == userId,
                cancellationToken);
        if (notification is null)
        {
            return NotFound();
        }

        notification.ReadAt ??= DateTime.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var unread = await dbContext.WmsNotifications
            .Where(item => item.UserId == userId && item.ReadAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var item in unread)
        {
            item.ReadAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
