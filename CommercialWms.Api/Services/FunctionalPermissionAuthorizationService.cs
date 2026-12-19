using System.Security.Claims;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class FunctionalPermissionAuthorizationService(CommercialWmsDbContext dbContext)
{
    public async Task<IReadOnlySet<string>> GetEffectivePermissionCodesAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (IsVanCoAdmin(principal))
        {
            return await GetAllActivePermissionCodesAsync(cancellationToken);
        }

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userId, out var parsedUserId))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var roleNames = principal.FindAll(ClaimTypes.Role)
            .Select(claim => (FunctionalPermissionRoleTypes.System, claim.Value))
            .ToHashSet();
        foreach (var claim in principal.FindAll("warehouse_scope"))
        {
            var split = claim.Value.Split(':', 2);
            if (split.Length == 2 && WarehouseAssignmentRoles.IsValid(split[1]))
            {
                roleNames.Add((FunctionalPermissionRoleTypes.Warehouse, split[1]));
            }
        }

        return await GetEffectivePermissionCodesAsync(parsedUserId, roleNames, cancellationToken);
    }

    public async Task<IReadOnlySet<string>> GetEffectivePermissionCodesAsync(
        int userId,
        IReadOnlyCollection<(string RoleType, string RoleName)> roleNames,
        CancellationToken cancellationToken)
    {
        var grantRoles = await (
            from grant in dbContext.FunctionalPermissionRoleGrants.AsNoTracking()
            join permission in dbContext.FunctionalPermissions.AsNoTracking()
                on grant.PermissionCode equals permission.Code
            where grant.IsGranted && permission.IsActive
            select new { grant.RoleType, grant.RoleName, grant.PermissionCode })
            .ToListAsync(cancellationToken);
        var effective = grantRoles
            .Where(item => roleNames.Contains((item.RoleType, item.RoleName)))
            .Select(item => item.PermissionCode)
            .ToHashSet(StringComparer.Ordinal);
        var overrides = await (
            from permissionOverride in dbContext.FunctionalPermissionUserOverrides.AsNoTracking()
            join permission in dbContext.FunctionalPermissions.AsNoTracking()
                on permissionOverride.PermissionCode equals permission.Code
            where permissionOverride.UserId == userId && permission.IsActive
            select new { permissionOverride.PermissionCode, permissionOverride.IsGranted })
            .ToListAsync(cancellationToken);
        foreach (var item in overrides)
        {
            if (item.IsGranted)
            {
                effective.Add(item.PermissionCode);
            }
            else
            {
                effective.Remove(item.PermissionCode);
            }
        }

        return effective;
    }

    public Task<string?> ResolvePermissionCodeAsync(
        string controllerName,
        string actionName,
        CancellationToken cancellationToken) =>
        dbContext.FunctionalPermissions.AsNoTracking()
            .Where(item => item.IsActive
                && item.ControllerName == controllerName
                && item.EndpointActionName == actionName)
            .Select(item => item.Code)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlySet<string>> GetAllActivePermissionCodesAsync(
        CancellationToken cancellationToken) =>
        (await dbContext.FunctionalPermissions.AsNoTracking()
            .Where(item => item.IsActive)
            .Select(item => item.Code)
            .ToListAsync(cancellationToken))
        .ToHashSet(StringComparer.Ordinal);

    public static bool IsVanCoAdmin(ClaimsPrincipal principal) =>
        string.Equals(principal.Identity?.Name, "VanCoAdmin", StringComparison.Ordinal)
        && principal.IsInRole(SystemRoles.SystemAdmin);
}
