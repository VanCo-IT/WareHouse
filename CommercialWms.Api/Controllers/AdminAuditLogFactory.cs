using System.Security.Claims;
using System.Text.Json;
using CommercialWms.Api.Entities;

namespace CommercialWms.Api.Controllers;

internal static class AdminAuditLogFactory
{
    public static AuditLog Create(
        ClaimsPrincipal actor,
        string actionName,
        string entityName,
        string? entityId,
        object? oldValues,
        object? newValues)
    {
        int? employeeId = int.TryParse(actor.FindFirst("employee_id")?.Value, out var parsedEmployeeId)
            ? parsedEmployeeId
            : null;
        var actorData = new
        {
            UserId = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value,
            UserName = actor.Identity?.Name
        };

        return new AuditLog
        {
            EmployeeId = employeeId,
            ActionName = actionName,
            EntityName = entityName,
            EntityId = entityId,
            OldValues = oldValues is null
                ? null
                : JsonSerializer.Serialize(new { Actor = actorData, Values = oldValues }),
            NewValues = newValues is null
                ? null
                : JsonSerializer.Serialize(new { Actor = actorData, Values = newValues }),
            CreatedAt = DateTime.UtcNow
        };
    }
}
