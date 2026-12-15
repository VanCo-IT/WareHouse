using System.Security.Claims;
using System.Reflection;
using CommercialWms.Api.Contracts.Auth;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class AdminUsersControllerTests
{
    [Fact]
    public async Task GetUsers_IncludesBootstrapAdminWithoutEmployeeAndEmployeeLinkedAccount()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<CommercialWmsDbContext>(options =>
            options.UseInMemoryDatabase($"AdminUsersTests-{Guid.NewGuid():N}"));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<CommercialWmsDbContext>();
        using var provider = services.BuildServiceProvider();
        var dbContext = provider.GetRequiredService<CommercialWmsDbContext>();
        await dbContext.Database.EnsureCreatedAsync();

        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var bootstrapAdmin = new ApplicationUser
        {
            UserName = "bootstrap-admin",
            IsActive = true
        };
        var adminCreateResult = await userManager.CreateAsync(bootstrapAdmin, "AdminPassword123!");
        Assert.True(adminCreateResult.Succeeded);

        var employee = new Employee
        {
            EmployeeCode = "EMP-100",
            FullName = "Warehouse Employee",
            Email = "employee@example.test",
            IsActive = true
        };
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync();

        var employeeUser = new ApplicationUser
        {
            UserName = "warehouse-employee",
            EmployeeId = employee.EmployeeId,
            IsActive = true
        };
        var employeeCreateResult = await userManager.CreateAsync(employeeUser, "EmployeePassword123!");
        Assert.True(employeeCreateResult.Succeeded);

        var controller = new AdminUsersController(dbContext, userManager);
        var result = await controller.GetUsers(CancellationToken.None);
        var response = Assert.IsType<OkObjectResult>(result.Result);
        var accounts = Assert.IsAssignableFrom<IReadOnlyList<AdminUserResponse>>(response.Value);

        var adminAccount = Assert.Single(accounts, account => account.UserName == "bootstrap-admin");
        Assert.Null(adminAccount.EmployeeId);
        Assert.Null(adminAccount.EmployeeCode);
        Assert.Null(adminAccount.EmployeeName);

        var linkedAccount = Assert.Single(accounts, account => account.UserName == "warehouse-employee");
        Assert.Equal(employee.EmployeeId, linkedAccount.EmployeeId);
        Assert.Equal(employee.EmployeeCode, linkedAccount.EmployeeCode);
        Assert.Equal(employee.FullName, linkedAccount.EmployeeName);
    }

    [Fact]
    public async Task GetUsers_RequiresSystemAdminRole()
    {
        var authorizationAttribute = Assert.Single(
            typeof(AdminUsersController).GetCustomAttributes<AuthorizeAttribute>());
        Assert.Equal(SystemRoles.SystemAdmin, authorizationAttribute.Roles);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization();
        using var provider = services.BuildServiceProvider();
        var authorizationService = provider.GetRequiredService<IAuthorizationService>();
        var policy = new AuthorizationPolicyBuilder()
            .RequireRole(authorizationAttribute.Roles!)
            .Build();
        var nonAdmin = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, SystemRoles.AreaManager)],
            "test"));

        var result = await authorizationService.AuthorizeAsync(
            nonAdmin,
            resource: null,
            policy.Requirements);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task CreateUser_RejectsSystemAdminRoleAssignment()
    {
        var (provider, dbContext, userManager) = await CreateIdentityServicesAsync();
        using (provider)
        {
            var controller = new AdminUsersController(dbContext, userManager);
            var result = await controller.CreateUser(
                new AdminUserCreateRequest
                {
                    EmployeeId = 1,
                    UserName = "someone-else",
                    Password = "StrongPassword123!",
                    SystemRole = SystemRoles.SystemAdmin
                },
                CancellationToken.None);

            Assert.IsType<BadRequestObjectResult>(result.Result);
            Assert.Empty(await dbContext.Users.ToListAsync());
        }
    }

    [Fact]
    public async Task CreateUser_RejectsReservedVanCoAdminUsername()
    {
        var (provider, dbContext, userManager) = await CreateIdentityServicesAsync();
        using (provider)
        {
            var controller = new AdminUsersController(dbContext, userManager);
            var result = await controller.CreateUser(
                new AdminUserCreateRequest
                {
                    EmployeeId = 1,
                    UserName = "vancoadmin",
                    Password = "StrongPassword123!"
                },
                CancellationToken.None);

            Assert.IsType<ConflictObjectResult>(result.Result);
            Assert.Empty(await dbContext.Users.ToListAsync());
        }
    }

    [Fact]
    public async Task UpdateUserRoles_RejectsAssigningSystemAdminToAnotherAccount()
    {
        var (provider, dbContext, userManager) = await CreateIdentityServicesAsync();
        using (provider)
        {
            var user = new ApplicationUser
            {
                UserName = "another-user",
                Email = "another-user@example.test",
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(user, "StrongPassword123!")).Succeeded);

            var controller = new AdminUsersController(dbContext, userManager);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, "-1")],
                        "test"))
                }
            };
            var result = await controller.UpdateUserRoles(
                user.Id,
                new AdminUserRolesUpdateRequest { SystemRoles = [SystemRoles.SystemAdmin] },
                CancellationToken.None);

            Assert.IsType<BadRequestObjectResult>(result);
            Assert.Empty(await userManager.GetRolesAsync(user));
        }
    }

    private static async Task<(ServiceProvider Provider, CommercialWmsDbContext DbContext, UserManager<ApplicationUser> UserManager)>
        CreateIdentityServicesAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<CommercialWmsDbContext>(options =>
            options.UseInMemoryDatabase($"AdminUsersTests-{Guid.NewGuid():N}"));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<CommercialWmsDbContext>();
        var provider = services.BuildServiceProvider();
        var dbContext = provider.GetRequiredService<CommercialWmsDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
        return (provider, dbContext, provider.GetRequiredService<UserManager<ApplicationUser>>());
    }
}
