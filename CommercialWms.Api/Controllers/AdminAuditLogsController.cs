using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SystemAdmin)]
[Route("api/admin/audit-logs")]
public sealed class AdminAuditLogsController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AuditLog>>> GetRecentAuditLogs(
        [FromQuery] string? entityName,
        [FromQuery] string? actionName,
        CancellationToken cancellationToken)
    {
        var logs = dbContext.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entityName))
        {
            var entity = entityName.Trim();
            logs = logs.Where(item => item.EntityName == entity);
        }
        if (!string.IsNullOrWhiteSpace(actionName))
        {
            var action = actionName.Trim();
            logs = logs.Where(item => item.ActionName == action);
        }

        var result = await logs
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.AuditLogId)
            .Take(500)
            .ToListAsync(cancellationToken);
        return Ok(result);
    }
}
