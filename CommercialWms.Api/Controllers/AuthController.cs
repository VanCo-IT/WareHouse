using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Data;
using System.ComponentModel.DataAnnotations;
using CommercialWms.Api.Contracts.Auth;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    CommercialWmsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IConfiguration configuration,
    FunctionalPermissionAuthorizationService permissionService) : ControllerBase
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(60);

    [AllowAnonymous]
    [HttpPost("bootstrap-admin")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LoginResponse>> BootstrapAdmin(
        BootstrapAdminRequest request,
        CancellationToken cancellationToken)
    {
        var configuredKey = configuration["Authentication:BootstrapKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Administrator bootstrap is not enabled."
            });
        }
        if (!FixedTimeEquals(configuredKey, request.BootstrapKey))
        {
            return Unauthorized();
        }
        if (string.Equals(request.UserName.Trim(), "VanCoAdmin", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The VanCoAdmin identity is reserved for SystemAdmin provisioning."
            });
        }

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;
        var adminRoleExists = await dbContext.UserRoles
            .Join(
                dbContext.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (_, role) => role)
            .AnyAsync(role => role.Name == SystemRoles.Admin, cancellationToken);
        if (adminRoleExists)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Administrator is already initialized."
            });
        }

        var user = new ApplicationUser
        {
            UserName = request.UserName.Trim(),
            Email = new EmailAddressAttribute().IsValid(request.UserName.Trim())
                ? request.UserName.Trim()
                : null,
            IsActive = true
        };
        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Administrator account could not be created.",
                Detail = string.Join(" ", createResult.Errors.Select(error => error.Description))
            });
        }

        var roleResult = await userManager.AddToRoleAsync(user, SystemRoles.Admin);
        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Problem(
                title: "Administrator role could not be assigned.",
                detail: string.Join(" ", roleResult.Errors.Select(error => error.Description)),
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var bootstrapActor = new ClaimsPrincipal(new ClaimsIdentity(
        [
                new Claim(ClaimTypes.NameIdentifier, "AdminBootstrap"),
                new Claim(ClaimTypes.Name, "AdminBootstrap")
        ],
        "AdminBootstrap"));
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
                bootstrapActor,
                "Bootstrap",
                "ApplicationUser",
                user.Id.ToString(),
                null,
                new { user.UserName, user.EmployeeId, SystemRole = SystemRoles.Admin }));
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        var response = await CreateLoginResponseAsync(user, cancellationToken);
        return CreatedAtAction(nameof(GetCurrentUser), null, response);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var identifier = request.UserName.Trim();
        var user = await userManager.FindByNameAsync(identifier)
            ?? await userManager.FindByEmailAsync(identifier);
        if (user is null)
        {
            return InvalidCredentials();
        }
        if (!user.IsActive || (user.EmployeeId.HasValue
            && !await dbContext.Employees.AsNoTracking().AnyAsync(
                employee => employee.EmployeeId == user.EmployeeId.Value && employee.IsActive,
                cancellationToken)))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Tài khoản đã bị vô hiệu hóa."
            });
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, true);
        if (result.IsLockedOut)
        {
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Tài khoản tạm khóa do đăng nhập thất bại nhiều lần."
            });
        }
        if (result.IsNotAllowed)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Tài khoản chưa được phép đăng nhập."
            });
        }
        if (!result.Succeeded)
        {
            return InvalidCredentials();
        }
        if (!await HasValidSystemAdminIdentityAsync(user, cancellationToken))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "SystemAdmin access is restricted to the unique VanCoAdmin account."
            });
        }

        var loginActor = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty)
        ],
        "login"));
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            loginActor,
            "Login",
            "ApplicationUser",
            user.Id.ToString(),
            null,
            new { Succeeded = true }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(await CreateLoginResponseAsync(user, cancellationToken));
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthenticatedUserResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthenticatedUserResponse>> GetCurrentUser(
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null || !user.IsActive)
        {
            return Unauthorized();
        }
        if (user.EmployeeId.HasValue
            && !await dbContext.Employees.AsNoTracking().AnyAsync(
                employee => employee.EmployeeId == user.EmployeeId.Value && employee.IsActive,
                cancellationToken))
        {
            return Unauthorized();
        }

        var roles = await userManager.GetRolesAsync(user);
        var warehouseScopes = await GetWarehouseScopesAsync(user, cancellationToken);
        return Ok(new AuthenticatedUserResponse(
            user.Id,
            user.UserName ?? string.Empty,
            user.EmployeeId,
            roles.ToArray(),
            warehouseScopes,
            await GetFunctionalPermissionsAsync(user, roles.ToArray(), warehouseScopes, cancellationToken)));
    }

    private async Task<LoginResponse> CreateLoginResponseAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        var signingKey = configuration["Authentication:Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
        {
            throw new InvalidOperationException(
                "Authentication:Jwt:SigningKey must contain at least 32 UTF-8 bytes.");
        }

        var roles = await userManager.GetRolesAsync(user);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName ?? string.Empty)
        };
        if (user.EmployeeId.HasValue)
        {
            claims.Add(new Claim("employee_id", user.EmployeeId.Value.ToString()));
        }

        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var warehouseScopes = await GetWarehouseScopesAsync(user, cancellationToken);
        var functionalPermissions = await GetFunctionalPermissionsAsync(
            user, roles.ToArray(), warehouseScopes, cancellationToken);
        claims.AddRange(warehouseScopes.Select(scope => new Claim(
            "warehouse_scope",
            $"{scope.WarehouseId}:{scope.AssignmentRole}")));

        var now = DateTime.UtcNow;
        var expiresAt = now.Add(TokenLifetime);
        var issuer = configuration["Authentication:Jwt:Issuer"] ?? "CommercialWms";
        var audience = configuration["Authentication:Jwt:Audience"] ?? "CommercialWms.Web";
        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            now,
            expiresAt,
            new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                SecurityAlgorithms.HmacSha256));

        return new LoginResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt,
            new AuthenticatedUserResponse(
                user.Id,
                user.UserName ?? string.Empty,
                user.EmployeeId,
                roles.ToArray(),
                warehouseScopes,
                functionalPermissions));
    }

    private async Task<IReadOnlyList<string>> GetFunctionalPermissionsAsync(
        ApplicationUser user,
        IReadOnlyList<string> roles,
        IReadOnlyList<WarehouseScopeResponse> warehouseScopes,
        CancellationToken cancellationToken)
    {
        if (string.Equals(user.UserName, "VanCoAdmin", StringComparison.Ordinal))
        {
            return (await permissionService.GetAllActivePermissionCodesAsync(cancellationToken))
                .OrderBy(permission => permission, StringComparer.Ordinal)
                .ToArray();
        }

        var roleNames = roles
            .Select(role => (FunctionalPermissionRoleTypes.System, role))
            .Concat(warehouseScopes.Select(scope =>
                (FunctionalPermissionRoleTypes.Warehouse, scope.AssignmentRole)))
            .ToArray();
        var permissions = await permissionService.GetEffectivePermissionCodesAsync(
            user.Id, roleNames, cancellationToken);
        return permissions.OrderBy(permission => permission, StringComparer.Ordinal).ToArray();
    }

    private async Task<IReadOnlyList<WarehouseScopeResponse>> GetWarehouseScopesAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        if (!user.EmployeeId.HasValue)
        {
            return [];
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return await (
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
            orderby warehouse.WarehouseCode
            select new WarehouseScopeResponse(
                warehouse.WarehouseId,
                warehouse.WarehouseCode,
                warehouse.WarehouseName,
                assignment.AssignmentRole))
            .ToListAsync(cancellationToken);
    }

    private UnauthorizedObjectResult InvalidCredentials() =>
        Unauthorized(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Tên đăng nhập/email hoặc mật khẩu không chính xác."
        });

    private async Task<bool> HasValidSystemAdminIdentityAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        var roles = await userManager.GetRolesAsync(user);
        var isReservedAccount = string.Equals(user.UserName, "VanCoAdmin", StringComparison.OrdinalIgnoreCase);
        var hasSystemAdminRole = roles.Contains(SystemRoles.SystemAdmin, StringComparer.Ordinal);
        if (!isReservedAccount && !hasSystemAdminRole)
        {
            return true;
        }
        if (!string.Equals(user.UserName, "VanCoAdmin", StringComparison.Ordinal)
            || roles.Count != 1
            || !hasSystemAdminRole)
        {
            return false;
        }

        var assignedSystemAdmins = await (
            from userRole in dbContext.UserRoles.AsNoTracking()
            join role in dbContext.Roles.AsNoTracking()
                on userRole.RoleId equals role.Id
            where role.Name == SystemRoles.SystemAdmin
            select userRole.UserId)
            .ToListAsync(cancellationToken);
        return assignedSystemAdmins.Count == 1 && assignedSystemAdmins[0] == user.Id;
    }

    private static bool FixedTimeEquals(string expected, string provided)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        return expectedBytes.Length == providedBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }
}
