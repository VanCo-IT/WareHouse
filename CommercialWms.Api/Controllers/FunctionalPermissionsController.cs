using System.Security.Claims;
using System.Text.RegularExpressions;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/admin/functional-permissions")]
[Authorize(Roles = SystemRoles.SystemAdmin)]
public sealed class FunctionalPermissionsController(
    CommercialWmsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    FunctionalPermissionAuthorizationService permissionService) : ControllerBase
{
    [HttpGet("catalog")]
    public async Task<ActionResult<IReadOnlyList<PermissionCatalogResponse>>> GetCatalog(
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }

        var catalog = await dbContext.FunctionalPermissions.AsNoTracking()
            .OrderBy(item => item.SortOrder)
            .Select(item => new PermissionCatalogResponse(
                item.Code, item.ModuleCode, item.ModuleName, item.ActionName,
                item.DisplayName, item.SortOrder, item.IsActive, item.ControllerName, item.EndpointActionName))
            .ToListAsync(cancellationToken);
        return Ok(catalog);
    }

    [HttpPost("catalog")]
    public async Task<ActionResult<PermissionCatalogResponse>> CreatePermission(
        CreatePermissionRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }
        if (!IsStableCode(request.Code)
            || !IsStableCode(request.ModuleCode)
            || string.IsNullOrWhiteSpace(request.ModuleName)
            || string.IsNullOrWhiteSpace(request.ActionName)
            || string.IsNullOrWhiteSpace(request.DisplayName)
            || string.IsNullOrWhiteSpace(request.ControllerName)
            || string.IsNullOrWhiteSpace(request.EndpointActionName)
            || request.ModuleName.Length > 100
            || request.ActionName.Length > 100
            || request.DisplayName.Length > 160
            || request.ControllerName.Length > 100
            || request.EndpointActionName.Length > 120)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Permission code and endpoint mapping are invalid."
            });
        }
        if (await dbContext.FunctionalPermissions.AnyAsync(
                item => item.Code == request.Code
                    || (item.ControllerName == request.ControllerName
                        && item.EndpointActionName == request.EndpointActionName
                        && item.IsActive),
                cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The permission code or active endpoint mapping already exists."
            });
        }

        var permission = new FunctionalPermission
        {
            Code = request.Code,
            ModuleCode = request.ModuleCode,
            ModuleName = request.ModuleName.Trim(),
            ActionName = request.ActionName.Trim(),
            DisplayName = request.DisplayName.Trim(),
            SortOrder = request.SortOrder ?? 10_000,
            IsActive = true,
            ControllerName = request.ControllerName.Trim(),
            EndpointActionName = request.EndpointActionName.Trim()
        };
        dbContext.FunctionalPermissions.Add(permission);
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "CreateFunctionalPermission",
            "FunctionalPermission",
            permission.Code,
            null,
            new
            {
                permission.Code, permission.ModuleCode, permission.ModuleName, permission.ActionName,
                permission.DisplayName, permission.ControllerName, permission.EndpointActionName, permission.IsActive
            }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(
            nameof(GetCatalog),
            new PermissionCatalogResponse(
                permission.Code, permission.ModuleCode, permission.ModuleName,
                permission.ActionName, permission.DisplayName, permission.SortOrder,
                permission.IsActive, permission.ControllerName, permission.EndpointActionName));
    }

    [HttpDelete("catalog/{permissionCode}")]
    public async Task<IActionResult> DeactivatePermission(
        string permissionCode,
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }

        var permission = await dbContext.FunctionalPermissions
            .SingleOrDefaultAsync(item => item.Code == permissionCode, cancellationToken);
        if (permission is null)
        {
            return NotFound();
        }
        if (!permission.IsActive)
        {
            return NoContent();
        }

        permission.IsActive = false;
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "DeactivateFunctionalPermission",
            "FunctionalPermission",
            permission.Code,
            new { IsActive = true },
            new { permission.IsActive }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("catalog/{permissionCode}/active")]
    public async Task<IActionResult> SetPermissionActive(
        string permissionCode,
        SetPermissionActiveRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }

        var permission = await dbContext.FunctionalPermissions
            .SingleOrDefaultAsync(item => item.Code == permissionCode, cancellationToken);
        if (permission is null)
        {
            return NotFound();
        }
        if (permission.IsActive == request.IsActive)
        {
            return NoContent();
        }
        if (request.IsActive
            && permission.ControllerName is not null
            && await dbContext.FunctionalPermissions.AnyAsync(
                item => item.IsActive
                    && item.ControllerName == permission.ControllerName
                    && item.EndpointActionName == permission.EndpointActionName
                    && item.Code != permission.Code,
                cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Another active permission already maps to this endpoint."
            });
        }

        var oldValue = permission.IsActive;
        permission.IsActive = request.IsActive;
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            request.IsActive ? "ActivateFunctionalPermission" : "DeactivateFunctionalPermission",
            "FunctionalPermission",
            permission.Code,
            new { IsActive = oldValue },
            new { permission.IsActive }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("roles")]
    public async Task<ActionResult<IReadOnlyList<FunctionalPermissionRoleDefinition>>> GetRoles(
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }

        var systemRoles = await dbContext.Roles.AsNoTracking()
            .Where(role => role.Name != SystemRoles.SystemAdmin && role.Name != null)
            .OrderBy(role => role.Name)
            .Select(role => new FunctionalPermissionRoleDefinition(
                FunctionalPermissionRoleTypes.System,
                role.Name!,
                role.Name!))
            .ToListAsync(cancellationToken);
        var warehouseRoles = FunctionalPermissionCatalog.Roles
            .Where(role => role.RoleType == FunctionalPermissionRoleTypes.Warehouse);
        return Ok(systemRoles.Concat(warehouseRoles).ToArray());
    }

    [HttpGet("roles/{roleType}/{roleName}")]
    public async Task<ActionResult<RolePermissionResponse>> GetRolePermissions(
        string roleType,
        string roleName,
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }
        if (!await IsKnownRoleAsync(roleType, roleName, cancellationToken))
        {
            return NotFound();
        }

        var permissions = await dbContext.FunctionalPermissions.AsNoTracking()
            .OrderBy(item => item.SortOrder)
            .ToListAsync(cancellationToken);
        var grants = await dbContext.FunctionalPermissionRoleGrants.AsNoTracking()
            .Where(item => item.RoleType == roleType && item.RoleName == roleName)
            .ToDictionaryAsync(item => item.PermissionCode, item => item.IsGranted, cancellationToken);
        return Ok(new RolePermissionResponse(
            roleType,
            roleName,
            permissions.Select(permission =>
                new RolePermissionItem(permission.Code, permission.IsActive, grants.GetValueOrDefault(permission.Code)))));
    }

    [HttpPut("roles/{roleType}/{roleName}/{permissionCode}")]
    public async Task<IActionResult> SetRolePermission(
        string roleType,
        string roleName,
        string permissionCode,
        SetRolePermissionRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }
        if (!await IsKnownRoleAsync(roleType, roleName, cancellationToken)
            || !await dbContext.FunctionalPermissions.AnyAsync(
                item => item.Code == permissionCode && item.IsActive,
                cancellationToken))
        {
            return NotFound();
        }

        var key = new object[] { roleType, roleName, permissionCode };
        var existing = await dbContext.FunctionalPermissionRoleGrants.FindAsync(key, cancellationToken);
        bool? oldValue = existing?.IsGranted;
        if (oldValue == request.IsGranted)
        {
            return NoContent();
        }
        if (existing is null)
        {
            dbContext.FunctionalPermissionRoleGrants.Add(new FunctionalPermissionRoleGrant
            {
                RoleType = roleType,
                RoleName = roleName,
                PermissionCode = permissionCode,
                IsGranted = request.IsGranted
            });
        }
        else
        {
            existing.IsGranted = request.IsGranted;
        }

        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            request.IsGranted ? "GrantFunctionalPermission" : "RevokeFunctionalPermission",
            "FunctionalPermissionRoleGrant",
            $"{roleType}:{roleName}:{permissionCode}",
            new { IsGranted = oldValue },
            new { IsGranted = request.IsGranted }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("users")]
    public async Task<ActionResult<IReadOnlyList<UserPermissionSummary>>> GetUsers(
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }

        var users = await dbContext.Users.AsNoTracking()
            .OrderBy(user => user.UserName)
            .Select(user => new
            {
                user.Id,
                user.UserName,
                user.EmployeeId,
                user.IsActive
            })
            .ToListAsync(cancellationToken);
        var result = new List<UserPermissionSummary>(users.Count);
        foreach (var user in users)
        {
            var applicationUser = await userManager.FindByIdAsync(user.Id.ToString());
            if (applicationUser is null)
            {
                continue;
            }

            var roles = await userManager.GetRolesAsync(applicationUser);
            var roleNames = roles
                .Select(role => (FunctionalPermissionRoleTypes.System, role))
                .ToList();
            var warehouseRoles = new List<string>();
            if (user.EmployeeId.HasValue)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                warehouseRoles = await (
                    from assignment in dbContext.WarehouseEmployees.AsNoTracking()
                    join warehouse in dbContext.Warehouses.AsNoTracking()
                        on assignment.WarehouseId equals warehouse.WarehouseId
                    join employee in dbContext.Employees.AsNoTracking()
                        on assignment.EmployeeId equals employee.EmployeeId
                    where assignment.EmployeeId == user.EmployeeId.Value
                        && assignment.AssignedTo == null
                        && assignment.AssignedFrom <= today
                        && warehouse.IsActive
                        && employee.IsActive
                    select assignment.AssignmentRole)
                    .Distinct()
                    .ToListAsync(cancellationToken);
                roleNames.AddRange(warehouseRoles
                    .Where(WarehouseAssignmentRoles.IsValid)
                    .Select(role => (FunctionalPermissionRoleTypes.Warehouse, role)));
            }

            var effective = string.Equals(
                applicationUser.UserName, "VanCoAdmin", StringComparison.Ordinal)
                ? await permissionService.GetAllActivePermissionCodesAsync(cancellationToken)
                : await permissionService.GetEffectivePermissionCodesAsync(user.Id, roleNames, cancellationToken);
            var overrides = await dbContext.FunctionalPermissionUserOverrides.AsNoTracking()
                .Where(item => item.UserId == user.Id)
                .ToDictionaryAsync(item => item.PermissionCode, item => item.IsGranted, cancellationToken);
            result.Add(new UserPermissionSummary(
                user.Id, user.UserName ?? string.Empty, user.EmployeeId, user.IsActive,
                roles.ToArray(), warehouseRoles, effective, overrides));
        }

        return Ok(result);
    }

    [HttpPut("users/{userId:int}/overrides/{permissionCode}")]
    public async Task<IActionResult> SetUserOverride(
        int userId,
        string permissionCode,
        SetUserPermissionOverrideRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsVanCoAdmin())
        {
            return Forbid();
        }
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        {
            return Forbid();
        }
        if (actorId == userId)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "An administrator cannot change their own functional permissions."
            });
        }
        if (!await dbContext.FunctionalPermissions.AnyAsync(
                item => item.Code == permissionCode && item.IsActive,
                cancellationToken))
        {
            return NotFound();
        }

        var target = await userManager.FindByIdAsync(userId.ToString());
        if (target is null)
        {
            return NotFound();
        }
        if (await IsProtectedAccountAsync(target))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Functional permission overrides for VanCoAdmin cannot be changed."
            });
        }

        var key = new object[] { userId, permissionCode };
        var existing = await dbContext.FunctionalPermissionUserOverrides.FindAsync(key, cancellationToken);
        bool? oldValue = existing?.IsGranted;
        if (oldValue == request.IsGranted)
        {
            return NoContent();
        }
        if (request.IsGranted.HasValue)
        {
            if (existing is null)
            {
                dbContext.FunctionalPermissionUserOverrides.Add(new FunctionalPermissionUserOverride
                {
                    UserId = userId,
                    PermissionCode = permissionCode,
                    IsGranted = request.IsGranted.Value
                });
            }
            else
            {
                existing.IsGranted = request.IsGranted.Value;
            }
        }
        else if (existing is not null)
        {
            dbContext.FunctionalPermissionUserOverrides.Remove(existing);
        }

        var actionName = request.IsGranted switch
        {
            true => "GrantFunctionalPermissionOverride",
            false => "RevokeFunctionalPermissionOverride",
            null => "InheritFunctionalPermission"
        };
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            actionName,
            "FunctionalPermissionUserOverride",
            $"{userId}:{permissionCode}",
            new { IsGranted = oldValue },
            new { IsGranted = request.IsGranted }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private bool IsVanCoAdmin() =>
        FunctionalPermissionAuthorizationService.IsVanCoAdmin(User);

    private async Task<bool> IsKnownRoleAsync(
        string roleType,
        string roleName,
        CancellationToken cancellationToken)
    {
        if (roleType == FunctionalPermissionRoleTypes.Warehouse)
        {
            return WarehouseAssignmentRoles.IsValid(roleName);
        }
        if (roleType != FunctionalPermissionRoleTypes.System
            || string.Equals(roleName, SystemRoles.SystemAdmin, StringComparison.Ordinal))
        {
            return false;
        }

        return await dbContext.Roles.AsNoTracking()
            .AnyAsync(role => role.Name == roleName, cancellationToken);
    }

    private static bool IsStableCode(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && Regex.IsMatch(value, "^[a-z0-9]+(?:[.-][a-z0-9]+)*$", RegexOptions.CultureInvariant);

    private async Task<bool> IsProtectedAccountAsync(ApplicationUser user)
    {
        if (string.Equals(user.UserName, "VanCoAdmin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var roles = await userManager.GetRolesAsync(user);
        return roles.Contains(SystemRoles.SystemAdmin, StringComparer.Ordinal);
    }
}

public sealed record PermissionCatalogResponse(
    string Code,
    string ModuleCode,
    string ModuleName,
    string ActionName,
    string DisplayName,
    int SortOrder,
    bool IsActive,
    string? ControllerName,
    string? EndpointActionName);

public sealed record RolePermissionItem(string PermissionCode, bool IsActive, bool IsGranted);
public sealed record RolePermissionResponse(
    string RoleType,
    string RoleName,
    IEnumerable<RolePermissionItem> Permissions);
public sealed record SetRolePermissionRequest(bool IsGranted);
public sealed record SetUserPermissionOverrideRequest(bool? IsGranted);
public sealed record CreatePermissionRequest(
    string Code,
    string ModuleCode,
    string ModuleName,
    string ActionName,
    string DisplayName,
    string ControllerName,
    string EndpointActionName,
    int? SortOrder);
public sealed record SetPermissionActiveRequest(bool IsActive);
public sealed record UserPermissionSummary(
    int UserId,
    string UserName,
    int? EmployeeId,
    bool IsActive,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> WarehouseRoles,
    IReadOnlySet<string> EffectivePermissionCodes,
    IReadOnlyDictionary<string, bool> Overrides);
