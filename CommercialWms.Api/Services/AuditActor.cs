using System.Security.Claims;
using System.Text.Json;

namespace CommercialWms.Api.Services;

public sealed record AuditActor(int? EmployeeId, string? UserId, string? UserName)
{
    public static AuditActor FromClaimsPrincipal(ClaimsPrincipal principal)
    {
        int? employeeId = int.TryParse(principal.FindFirstValue("employee_id"), out var parsedEmployeeId)
            ? parsedEmployeeId
            : null;

        return new AuditActor(
            employeeId,
            principal.FindFirstValue(ClaimTypes.NameIdentifier),
            principal.Identity?.Name);
    }

    public string? SerializeValues(object? values)
    {
        return values is null
            ? null
            : JsonSerializer.Serialize(new
            {
                Actor = new { UserId, UserName },
                Values = values
            });
    }

    public static string? SerializeAuditValues(AuditActor? actor, object? values)
    {
        return values is null
            ? null
            : actor is null
                ? JsonSerializer.Serialize(values)
                : actor.SerializeValues(values);
    }
}
