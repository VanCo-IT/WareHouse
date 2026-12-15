using CommercialWms.Api.Contracts.Auth;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Claims;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SystemAdmin)]
[Route("api/admin/users")]
public sealed class AdminUsersController(
    CommercialWmsDbContext dbContext,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdminUserResponse>>> GetUsers(
        CancellationToken cancellationToken)
    {
        var users = await (
            from user in dbContext.ApplicationUsers.AsNoTracking()
            join employee in dbContext.Employees.AsNoTracking()
                on user.EmployeeId equals employee.EmployeeId into employeeGroup
            from employee in employeeGroup.DefaultIfEmpty()
            orderby employee == null, employee == null ? string.Empty : employee.EmployeeCode, user.UserName
            select new { user, employee })
            .ToListAsync(cancellationToken);

        var responses = new List<AdminUserResponse>(users.Count);
        foreach (var item in users)
        {
            responses.Add(new AdminUserResponse(
                item.user.Id,
                item.user.UserName ?? string.Empty,
                item.employee?.EmployeeId,
                item.employee?.EmployeeCode,
                item.employee?.FullName,
                (await userManager.GetRolesAsync(item.user)).ToArray(),
                item.user.IsActive));
        }

        return Ok(responses);
    }

    [HttpGet("roles")]
    public ActionResult<IReadOnlyList<AdminUserRoleOption>> GetSystemRoles()
    {
        IReadOnlyList<AdminUserRoleOption> roles =
        [
            new(SystemRoles.AreaManager, "Quản lý khu vực", true),
            new(SystemRoles.Accounting, "Kế toán", true),
            new(SystemRoles.VanCoTester, "Kiểm thử giới hạn sản phẩm/nhập/xuất", true),
            new(SystemRoles.Admin, "Quản trị nghiệp vụ cũ", false),
            new(SystemRoles.SystemAdmin, "Quản trị ứng dụng tối cao", false)
        ];
        return Ok(roles);
    }

    [HttpPost]
    public async Task<ActionResult<AdminUserResponse>> CreateUser(
        AdminUserCreateRequest request,
        CancellationToken cancellationToken)
    {
        if (string.Equals(request.UserName.Trim(), "VanCoAdmin", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The VanCoAdmin identity is reserved and cannot be created through user management."
            });
        }
        var assignableRoles = new[]
        {
            SystemRoles.AreaManager,
            SystemRoles.Accounting,
            SystemRoles.VanCoTester
        };
        if (!string.IsNullOrWhiteSpace(request.SystemRole)
            && !assignableRoles.Contains(request.SystemRole, StringComparer.Ordinal))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The requested system role cannot be assigned during account creation."
            });
        }
        if (!string.IsNullOrWhiteSpace(request.SystemRole)
            && !await dbContext.Roles.AnyAsync(
                item => item.Name == request.SystemRole,
                cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = $"The system role '{request.SystemRole}' has not been initialized."
            });
        }

        var employee = await dbContext.Employees
            .SingleOrDefaultAsync(
                item => item.EmployeeId == request.EmployeeId && item.IsActive,
                cancellationToken);
        if (employee is null)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "An active employee is required."
            });
        }

        if (await dbContext.ApplicationUsers.AnyAsync(
                item => item.EmployeeId == employee.EmployeeId,
                cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The employee already has a login account."
            });
        }

        var user = new ApplicationUser
        {
            EmployeeId = employee.EmployeeId,
            UserName = request.UserName.Trim(),
            Email = employee.Email,
            LockoutEnabled = true,
            IsActive = true
        };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "User account could not be created.",
                Detail = string.Join(" ", result.Errors.Select(error => error.Description))
            });
        }

        if (!string.IsNullOrWhiteSpace(request.SystemRole))
        {
            var roleResult = await userManager.AddToRoleAsync(user, request.SystemRole);
            if (!roleResult.Succeeded)
            {
                await userManager.DeleteAsync(user);
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "System role could not be assigned.",
                    Detail = string.Join(" ", roleResult.Errors.Select(error => error.Description))
                });
            }
        }

        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "Create",
            "ApplicationUser",
            user.Id.ToString(),
            null,
            new { user.UserName, user.EmployeeId, request.SystemRole, user.IsActive }));
        await dbContext.SaveChangesAsync(cancellationToken);

        var roles = await userManager.GetRolesAsync(user);
        return CreatedAtAction(
            nameof(GetUsers),
            new { id = user.Id },
            new AdminUserResponse(
                user.Id,
                user.UserName ?? string.Empty,
                employee.EmployeeId,
                employee.EmployeeCode,
                employee.FullName,
                roles.ToArray(),
                user.IsActive));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<AdminUserResponse>> UpdateUser(
        int id,
        AdminUserUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.ApplicationUsers
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound();
        }
        if (IsReservedSystemAdmin(user))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The VanCoAdmin account cannot be modified or locked through user management."
            });
        }
        if (!user.EmployeeId.HasValue)
        {
            return NotFound();
        }

        var currentUserId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var isActive = request.IsActive!.Value;
        if (!isActive && currentUserId == user.Id.ToString())
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The current administrator cannot deactivate their own account."
            });
        }

        var employee = await dbContext.Employees
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.EmployeeId == user.EmployeeId.Value, cancellationToken);
        if (employee is null)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The linked employee record is unavailable."
            });
        }

        if (isActive && !employee.IsActive)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "An account linked to an inactive employee cannot be activated."
            });
        }

        var oldValues = new { user.IsActive };
        user.IsActive = isActive;
        user.LockoutEnabled = true;
        user.LockoutEnd = isActive ? null : DateTimeOffset.MaxValue;
        if (isActive)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        if (!string.IsNullOrWhiteSpace(request.NewPassword))
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var passwordResult = await userManager.ResetPasswordAsync(user, token, request.NewPassword);
            if (!passwordResult.Succeeded)
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Password could not be reset.",
                    Detail = string.Join(" ", passwordResult.Errors.Select(error => error.Description))
                });
            }
            await userManager.ResetAccessFailedCountAsync(user);
        }

        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "Update",
            "ApplicationUser",
            user.Id.ToString(),
            oldValues,
            new { user.IsActive, PasswordReset = !string.IsNullOrWhiteSpace(request.NewPassword) }));
        await dbContext.SaveChangesAsync(cancellationToken);

        var roles = await userManager.GetRolesAsync(user);
        return Ok(new AdminUserResponse(
            user.Id,
            user.UserName ?? string.Empty,
            employee.EmployeeId,
            employee.EmployeeCode,
            employee.FullName,
            roles.ToArray(),
            user.IsActive));
    }

    [HttpPut("{id:int}/roles")]
    public async Task<IActionResult> UpdateUserRoles(
        int id,
        AdminUserRolesUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return NotFound();
        }
        if (IsReservedSystemAdmin(user))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "SystemAdmin privileges are reserved for the single VanCoAdmin identity."
            });
        }
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == user.Id.ToString())
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "An administrator cannot change their own system roles."
            });
        }

        if (request.SystemRoles is null
            || request.SystemRoles.Any(string.IsNullOrWhiteSpace))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "System roles must be provided as valid role names."
            });
        }

        var requestedRoles = request.SystemRoles
            .Select(role => role.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var assignableRoles = new[]
        {
            SystemRoles.Admin,
            SystemRoles.AreaManager,
            SystemRoles.Accounting,
            SystemRoles.VanCoTester
        };
        if (requestedRoles.Any(role => !assignableRoles.Contains(role, StringComparer.Ordinal))
            || requestedRoles.Contains(SystemRoles.Admin, StringComparer.Ordinal)
                && !await userManager.IsInRoleAsync(user, SystemRoles.Admin)
            || requestedRoles.Contains(SystemRoles.VanCoTester, StringComparer.Ordinal)
                && requestedRoles.Length != 1)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The requested system roles are not assignable or violate the restricted tester role."
            });
        }

        foreach (var role in requestedRoles)
        {
            if (!await userManager.IsInRoleAsync(user, role)
                && !await dbContext.Roles.AnyAsync(item => item.Name == role, cancellationToken))
            {
                return Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = $"The system role '{role}' has not been initialized."
                });
            }
        }

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;
        var oldRoles = (await userManager.GetRolesAsync(user)).ToArray();
        var removeRoles = oldRoles.Except(requestedRoles, StringComparer.Ordinal).ToArray();
        var addRoles = requestedRoles.Except(oldRoles, StringComparer.Ordinal).ToArray();
        var removeResult = removeRoles.Length == 0
            ? IdentityResult.Success
            : await userManager.RemoveFromRolesAsync(user, removeRoles);
        if (!removeResult.Succeeded)
        {
            return IdentityProblem("System roles could not be revoked.", removeResult);
        }

        var addResult = addRoles.Length == 0
            ? IdentityResult.Success
            : await userManager.AddToRolesAsync(user, addRoles);
        if (!addResult.Succeeded)
        {
            return IdentityProblem("System roles could not be assigned.", addResult);
        }

        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "UpdateRoles",
            "ApplicationUser",
            user.Id.ToString(),
            new { SystemRoles = oldRoles },
            new { SystemRoles = requestedRoles }));
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        return NoContent();
    }

    private static bool IsReservedSystemAdmin(ApplicationUser user) =>
        string.Equals(user.UserName, "VanCoAdmin", StringComparison.OrdinalIgnoreCase);

    private BadRequestObjectResult IdentityProblem(string title, IdentityResult result) =>
        BadRequest(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = title,
            Detail = string.Join(" ", result.Errors.Select(error => error.Description))
        });
}
