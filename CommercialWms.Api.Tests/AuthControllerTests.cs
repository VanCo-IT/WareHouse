using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CommercialWms.Api.Contracts.Auth;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc;
using Xunit;
using Microsoft.IdentityModel.Tokens;

namespace CommercialWms.Api.Tests;

public sealed class AuthControllerTests
{
    [Fact]
    public async Task Login_AcceptsUsernameOrEmailAndReturnsSignedExpiringJwt()
    {
        using var harness = await CreateAuthHarnessAsync();
        var user = new ApplicationUser
        {
            UserName = "warehouse-admin",
            Email = "admin@example.test",
            EmailConfirmed = true
        };
        var createResult = await harness.UserManager.CreateAsync(user, "Secure!Password123");
        Assert.True(createResult.Succeeded, string.Join(" ", createResult.Errors.Select(error => error.Description)));
        var roleResult = await harness.UserManager.AddToRoleAsync(user, SystemRoles.Admin);
        Assert.True(roleResult.Succeeded);
        Assert.NotEqual("Secure!Password123", user.PasswordHash);

        var usernameLogin = await harness.Controller.Login(
            new LoginRequest { UserName = "warehouse-admin", Password = "Secure!Password123" },
            CancellationToken.None);
        var emailLogin = await harness.Controller.Login(
            new LoginRequest { UserName = "admin@example.test", Password = "Secure!Password123" },
            CancellationToken.None);
        var response = Assert.IsType<LoginResponse>(
            Assert.IsType<OkObjectResult>(usernameLogin.Result).Value);
        var emailResponse = Assert.IsType<LoginResponse>(
            Assert.IsType<OkObjectResult>(emailLogin.Result).Value);
        Assert.Equal(user.Id, emailResponse.User.UserId);
        Assert.Contains(SystemRoles.Admin, response.User.Roles);

        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "CommercialWms.Tests",
            ValidateAudience = true,
            ValidAudience = "CommercialWms.Tests",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                System.Text.Encoding.UTF8.GetBytes(harness.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
        var principal = new JwtSecurityTokenHandler().ValidateToken(
            response.AccessToken,
            validationParameters,
            out var validatedToken);
        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);
        Assert.Equal(user.Id.ToString(), principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.True(principal.IsInRole(SystemRoles.Admin));
        Assert.True(jwt.ValidTo > DateTime.UtcNow);
        Assert.InRange(
            response.ExpiresAtUtc - DateTime.UtcNow,
            TimeSpan.FromMinutes(59),
            TimeSpan.FromMinutes(60));
    }

    [Fact]
    public async Task Login_ReturnsSameUnauthorizedErrorForUnknownUserAndWrongPassword()
    {
        using var harness = await CreateAuthHarnessAsync();
        var user = new ApplicationUser
        {
            UserName = "known-user",
            Email = "known@example.test"
        };
        var createResult = await harness.UserManager.CreateAsync(user, "Secure!Password123");
        Assert.True(createResult.Succeeded);

        var unknown = await harness.Controller.Login(
            new LoginRequest { UserName = "missing-user", Password = "Secure!Password123" },
            CancellationToken.None);
        var wrongPassword = await harness.Controller.Login(
            new LoginRequest { UserName = "known-user", Password = "Wrong!Password123" },
            CancellationToken.None);

        var unknownError = Assert.IsType<ProblemDetails>(
            Assert.IsType<UnauthorizedObjectResult>(unknown.Result).Value);
        var passwordError = Assert.IsType<ProblemDetails>(
            Assert.IsType<UnauthorizedObjectResult>(wrongPassword.Result).Value);
        Assert.Equal(unknownError.Title, passwordError.Title);
    }

    [Fact]
    public async Task Login_ReportsInactiveAndLockedAccounts()
    {
        using var harness = await CreateAuthHarnessAsync();
        var inactiveUser = new ApplicationUser
        {
            UserName = "inactive-user",
            Email = "inactive@example.test",
            IsActive = false
        };
        var inactiveCreate = await harness.UserManager.CreateAsync(inactiveUser, "Secure!Password123");
        Assert.True(inactiveCreate.Succeeded);
        var inactiveResult = await harness.Controller.Login(
            new LoginRequest { UserName = "inactive-user", Password = "Secure!Password123" },
            CancellationToken.None);
        Assert.Equal(
            StatusCodes.Status403Forbidden,
            Assert.IsType<ObjectResult>(inactiveResult.Result).StatusCode);

        var user = new ApplicationUser
        {
            UserName = "lockout-user",
            Email = "lockout@example.test"
        };
        var createResult = await harness.UserManager.CreateAsync(user, "Secure!Password123");
        Assert.True(createResult.Succeeded);
        ActionResult<LoginResponse>? lastResult = null;
        for (var attempt = 0; attempt < 6; attempt++)
        {
            lastResult = await harness.Controller.Login(
                new LoginRequest { UserName = "lockout-user", Password = "Wrong!Password123" },
                CancellationToken.None);
        }

        Assert.Equal(
            StatusCodes.Status423Locked,
            Assert.IsType<ObjectResult>(lastResult!.Result).StatusCode);
    }

    [Fact]
    public async Task Login_RejectsAnAccountLinkedToAnInactiveEmployee()
    {
        using var harness = await CreateAuthHarnessAsync();
        var employee = new Employee
        {
            EmployeeCode = "EMP-INACTIVE",
            FullName = "Inactive Employee",
            IsActive = false
        };
        harness.DbContext.Employees.Add(employee);
        await harness.DbContext.SaveChangesAsync();
        var user = new ApplicationUser
        {
            UserName = "inactive-employee",
            Email = "inactive-employee@example.test",
            EmployeeId = employee.EmployeeId
        };
        var createResult = await harness.UserManager.CreateAsync(user, "Secure!Password123");
        Assert.True(createResult.Succeeded);

        var response = await harness.Controller.Login(
            new LoginRequest { UserName = user.UserName!, Password = "Secure!Password123" },
            CancellationToken.None);

        Assert.Equal(
            StatusCodes.Status403Forbidden,
            Assert.IsType<ObjectResult>(response.Result).StatusCode);
    }

    [Fact]
    public async Task BootstrapAdmin_RequiresConfiguredSecretAndCanOnlySucceedOnce()
    {
        using var harness = await CreateAuthHarnessAsync();
        var reservedIdentity = await harness.Controller.BootstrapAdmin(
            new BootstrapAdminRequest
            {
                BootstrapKey = harness.BootstrapKey,
                UserName = "vancoadmin",
                Password = "Secure!Password123"
            },
            CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(reservedIdentity.Result);
        Assert.Empty(harness.DbContext.Users);

        var invalidKey = await harness.Controller.BootstrapAdmin(
            new BootstrapAdminRequest
            {
                BootstrapKey = "incorrect",
                UserName = "root@example.test",
                Password = "Secure!Password123"
            },
            CancellationToken.None);
        Assert.IsType<UnauthorizedResult>(invalidKey.Result);

        var request = new BootstrapAdminRequest
        {
            BootstrapKey = harness.BootstrapKey,
            UserName = "root@example.test",
            Password = "Secure!Password123"
        };
        var created = await harness.Controller.BootstrapAdmin(request, CancellationToken.None);
        var loginResponse = Assert.IsType<LoginResponse>(
            Assert.IsType<CreatedAtActionResult>(created.Result).Value);
        Assert.Contains(SystemRoles.Admin, loginResponse.User.Roles);

        var administrator = Assert.Single(harness.DbContext.Users);
        Assert.NotEqual(request.Password, administrator.PasswordHash);
        Assert.True(administrator.LockoutEnabled);
        Assert.Contains(harness.DbContext.AuditLogs, log => log.ActionName == "Bootstrap");
        var repeated = await harness.Controller.BootstrapAdmin(request, CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(repeated.Result);
        Assert.Single(harness.DbContext.Users);
    }

    [Theory]
    [InlineData("VanCoAdmin", null)]
    [InlineData("another-admin", SystemRoles.SystemAdmin)]
    public async Task Login_RejectsInvalidSystemAdminIdentity(string userName, string? systemRole)
    {
        using var harness = await CreateAuthHarnessAsync();
        if (systemRole is not null)
        {
            var roleManager = harness.Provider.GetRequiredService<RoleManager<IdentityRole<int>>>();
            var roleResult = await roleManager.CreateAsync(new IdentityRole<int>(systemRole));
            Assert.True(roleResult.Succeeded, string.Join(" ", roleResult.Errors.Select(error => error.Description)));
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = $"{userName}@example.test",
            IsActive = true
        };
        var userResult = await harness.UserManager.CreateAsync(user, "Secure!Password123");
        Assert.True(userResult.Succeeded, string.Join(" ", userResult.Errors.Select(error => error.Description)));
        if (systemRole is not null)
        {
            var roleAssignment = await harness.UserManager.AddToRoleAsync(user, systemRole);
            Assert.True(roleAssignment.Succeeded, string.Join(" ", roleAssignment.Errors.Select(error => error.Description)));
        }

        var response = await harness.Controller.Login(
            new LoginRequest { UserName = userName, Password = "Secure!Password123" },
            CancellationToken.None);

        Assert.Equal(
            StatusCodes.Status403Forbidden,
            Assert.IsType<ObjectResult>(response.Result).StatusCode);
    }

    [Fact]
    public async Task Login_AllowsVanCoAdminWithOnlySystemAdminRole()
    {
        using var harness = await CreateAuthHarnessAsync();
        var roleManager = harness.Provider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        var roleResult = await roleManager.CreateAsync(new IdentityRole<int>(SystemRoles.SystemAdmin));
        Assert.True(roleResult.Succeeded, string.Join(" ", roleResult.Errors.Select(error => error.Description)));
        var user = new ApplicationUser
        {
            UserName = "VanCoAdmin",
            Email = "vancoadmin@example.test",
            IsActive = true
        };
        var userResult = await harness.UserManager.CreateAsync(user, "Secure!Password123");
        Assert.True(userResult.Succeeded, string.Join(" ", userResult.Errors.Select(error => error.Description)));
        var roleAssignment = await harness.UserManager.AddToRoleAsync(user, SystemRoles.SystemAdmin);
        Assert.True(roleAssignment.Succeeded, string.Join(" ", roleAssignment.Errors.Select(error => error.Description)));

        var response = await harness.Controller.Login(
            new LoginRequest { UserName = "VanCoAdmin", Password = "Secure!Password123" },
            CancellationToken.None);

        var login = Assert.IsType<LoginResponse>(
            Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { SystemRoles.SystemAdmin }, login.User.Roles);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(login.AccessToken);
        var roleClaims = token.Claims
            .Where(claim => claim.Type is "role" or ClaimTypes.Role)
            .Select(claim => claim.Value)
            .ToArray();
        Assert.Equal(new[] { SystemRoles.SystemAdmin }, roleClaims);
    }

    [Fact]
    public async Task Login_DemoProfilesReturnJwtWithExpectedRoleAndWarehouseScopes()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddDbContext<CommercialWmsDbContext>(options =>
            options.UseInMemoryDatabase($"DemoLoginTests-{Guid.NewGuid():N}"));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<CommercialWmsDbContext>()
            .AddSignInManager();
        using var provider = services.BuildServiceProvider();

        var dbContext = provider.GetRequiredService<CommercialWmsDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var profiles = new[]
        {
            new DemoProfile("Administrator", SystemRoles.Admin, null, null),
            new DemoProfile("DongNaiManager", null, 1, WarehouseAssignmentRoles.Manager),
            new DemoProfile("QualityControl", null, 1, WarehouseAssignmentRoles.QualityControl),
            new DemoProfile("WarehouseStaff", null, 2, WarehouseAssignmentRoles.Staff)
        };
        var signingKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:SigningKey"] = signingKey,
                ["Authentication:Jwt:Issuer"] = "CommercialWms.Tests",
                ["Authentication:Jwt:Audience"] = "CommercialWms.Tests"
            })
            .Build();

        foreach (var warehouseId in new[] { 1, 2 })
        {
            dbContext.Warehouses.Add(new Warehouse
            {
                WarehouseId = warehouseId,
                WarehouseCode = $"WH-{warehouseId}",
                WarehouseName = $"Warehouse {warehouseId}",
                Address = "Test"
            });
        }

        await dbContext.SaveChangesAsync();
        foreach (var profile in profiles)
        {
            var userName = $"{profile.Key.ToLowerInvariant()}-{Guid.NewGuid():N}@example.test";
            var password = $"Dm{Guid.NewGuid():N}9!";
            int? employeeId = null;
            if (profile.WarehouseId.HasValue)
            {
                var employee = new Employee
                {
                    EmployeeCode = $"EMP-{Guid.NewGuid():N}"[..30],
                    FullName = profile.Key,
                    Email = userName,
                    IsActive = true
                };
                dbContext.Employees.Add(employee);
                await dbContext.SaveChangesAsync();
                employeeId = employee.EmployeeId;
                dbContext.WarehouseEmployees.Add(new WarehouseEmployee
                {
                    WarehouseId = profile.WarehouseId.Value,
                    EmployeeId = employeeId.Value,
                    AssignmentRole = profile.AssignmentRole!,
                    AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
                });
                await dbContext.SaveChangesAsync();
            }

            var user = new ApplicationUser
            {
                UserName = userName,
                Email = userName,
                EmployeeId = employeeId,
                IsActive = true
            };
            var createResult = await userManager.CreateAsync(user, password);
            Assert.True(createResult.Succeeded, string.Join(" ", createResult.Errors.Select(error => error.Description)));
            if (profile.SystemRole is not null)
            {
                var roleResult = await userManager.AddToRoleAsync(user, profile.SystemRole);
                Assert.True(roleResult.Succeeded, string.Join(" ", roleResult.Errors.Select(error => error.Description)));
            }

            var controller = new AuthController(
                dbContext,
                userManager,
                provider.GetRequiredService<SignInManager<ApplicationUser>>(),
                configuration,
                new FunctionalPermissionAuthorizationService(dbContext));
            var result = await controller.Login(
                new LoginRequest { UserName = userName, Password = password },
                CancellationToken.None);
            var response = Assert.IsType<LoginResponse>(Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(result.Result).Value);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
            var tokenPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
                jwt.Claims,
                "Bearer",
                ClaimTypes.Name,
                ClaimTypes.Role));
            var auditActor = AuditActor.FromClaimsPrincipal(tokenPrincipal);

            Assert.Equal(profile.SystemRole is null ? [] : [profile.SystemRole], response.User.Roles);
            Assert.Equal(user.Id.ToString(), auditActor.UserId);
            Assert.Equal(user.UserName, auditActor.UserName);
            Assert.Equal(user.EmployeeId, auditActor.EmployeeId);
            if (profile.WarehouseId.HasValue)
            {
                Assert.Single(response.User.WarehouseScopes, scope =>
                    scope.WarehouseId == profile.WarehouseId.Value
                    && scope.AssignmentRole == profile.AssignmentRole);
            }
            else
            {
                Assert.Empty(response.User.WarehouseScopes);
            }
            if (profile.WarehouseId.HasValue)
            {
                Assert.Contains(jwt.Claims, claim =>
                    claim.Type == "warehouse_scope"
                    && claim.Value == $"{profile.WarehouseId}:{profile.AssignmentRole}");
            }
            else
            {
                Assert.DoesNotContain(jwt.Claims, claim => claim.Type == "warehouse_scope");
            }
            if (profile.SystemRole is not null)
            {
                Assert.Contains(response.User.Roles, role => role == profile.SystemRole);
                Assert.Contains(jwt.Claims, claim =>
                    claim.Type is "role" or ClaimTypes.Role && claim.Value == profile.SystemRole);
            }

            if (profile.Key == "DongNaiManager")
            {
                var scopeAuthorization = new WarehouseScopeAuthorizationService(dbContext);
                Assert.True(scopeAuthorization.HasWarehouseRole(
                    tokenPrincipal,
                    1,
                    WarehouseAssignmentRoles.Manager));
                Assert.False(scopeAuthorization.HasWarehouseRole(
                    tokenPrincipal,
                    2,
                    WarehouseAssignmentRoles.Manager));
            }
        }
    }

    [Fact]
    public void DemoLoginEndpoint_IsUnavailableInProduction()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DemoLogin:Enabled"] = "true" })
            .Build();
        var demoService = new DemoLoginService(null!, null!, null!, configuration);
        var environment = new TestWebHostEnvironment("Production");
        var controller = new DemoLoginController(demoService, environment);

        var response = controller.GetAccounts();

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(response.Result);
    }

    [Fact]
    public void DemoLoginEndpoint_IsUnavailableInDemoEnvironment()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DemoLogin:Enabled"] = "true" })
            .Build();
        var demoService = new DemoLoginService(null!, null!, null!, configuration);
        var environment = new TestWebHostEnvironment("Demo");
        var controller = new DemoLoginController(demoService, environment);

        var response = controller.GetAccounts();

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(response.Result);
    }

    [Fact]
    public void DemoLoginEndpoint_IsUnavailableWhenFeatureFlagIsOff()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DemoLogin:Enabled"] = "false" })
            .Build();
        var demoService = new DemoLoginService(null!, null!, null!, configuration);
        var environment = new TestWebHostEnvironment("Development");
        var controller = new DemoLoginController(demoService, environment);

        var response = controller.GetAccounts();

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(response.Result);
    }

    [Fact]
    public void DemoLoginEndpoint_ReturnsConfiguredCredentialForDevelopmentOnly()
    {
        var definitions = new[]
        {
            ("SystemAdmin", "VanCoAdmin"),
            ("Administrator", "Quản trị viên"),
            ("DongNaiManager", "Quản lý kho Đồng Nai"),
            ("QualityControl", "Kiểm soát chất lượng"),
            ("WarehouseStaff", "Nhân viên kho")
        };
        var expectedAccounts = definitions.Select((definition, index) => (
            Label: definition.Item2,
            UserName: index == 0
                ? "VanCoAdmin"
                : $"demo-{definition.Item1.ToLowerInvariant()}-{Guid.NewGuid():N}@example.test",
            Password: $"Dm{Guid.NewGuid():N}9!"))
            .ToArray();
        var settings = new Dictionary<string, string?> { ["DemoLogin:Enabled"] = "true" };
        settings["Authentication:SystemAdmin:Password"] = expectedAccounts[0].Password;
        for (var index = 0; index < definitions.Length; index++)
        {
            if (definitions[index].Item1 == "SystemAdmin")
            {
                continue;
            }

            var key = definitions[index].Item1;
            settings[$"DemoLogin:Accounts:{key}:UserName"] = expectedAccounts[index].UserName;
            settings[$"DemoLogin:Accounts:{key}:Password"] = expectedAccounts[index].Password;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var controller = new DemoLoginController(
            new DemoLoginService(null!, null!, null!, configuration),
            new TestWebHostEnvironment("Development"));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        var response = controller.GetAccounts();

        var result = Assert.IsType<OkObjectResult>(response.Result);
        var accounts = Assert.IsType<DemoLoginAccountResponse[]>(result.Value);
        Assert.Equal(expectedAccounts.Select(account => account.Label), accounts.Select(account => account.Label));
        Assert.Equal(expectedAccounts.Select(account => account.UserName), accounts.Select(account => account.UserName));
        Assert.Equal(expectedAccounts.Select(account => account.Password), accounts.Select(account => account.Password));
        Assert.Equal("no-store", controller.Response.Headers.CacheControl);
    }

    [Fact]
    public void CentralWarehouseQuickLoginEndpoint_ReturnsOnlyTheTwoConfiguredAccounts()
    {
        var settings = new Dictionary<string, string?>
        {
            ["WarehouseQuickLogin:Enabled"] = "true",
            ["WarehouseTestAccounts:NVKhoTong:Password"] = "NvDemo!Password123",
            ["WarehouseTestAccounts:QLKhoTong:Password"] = "QlDemo!Password123",
            ["DemoLogin:Accounts:Administrator:UserName"] = "unrelated-admin",
            ["DemoLogin:Accounts:Administrator:Password"] = "Unrelated!Password123"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var controller = new DemoLoginController(
            new DemoLoginService(null!, null!, null!, configuration),
            new TestWebHostEnvironment("Development"));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };

        var response = controller.GetCentralWarehouseAccounts();

        var result = Assert.IsType<OkObjectResult>(response.Result);
        var accounts = Assert.IsType<DemoLoginAccountResponse[]>(result.Value);
        Assert.Equal(new[] { "NVKhoTong", "QLKhoTong" }, accounts.Select(account => account.UserName));
        Assert.Equal(new[] { "NVKhoTong", "QLKhoTong" }, accounts.Select(account => account.Label));
        Assert.Equal(new[] { "NvDemo!Password123", "QlDemo!Password123" }, accounts.Select(account => account.Password));
        Assert.Equal("no-store", controller.Response.Headers.CacheControl);
    }

    [Fact]
    public void CentralWarehouseQuickLoginEndpoint_IsUnavailableOutsideEnabledDevelopment()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WarehouseQuickLogin:Enabled"] = "true"
            })
            .Build();
        var controller = new DemoLoginController(
            new DemoLoginService(null!, null!, null!, configuration),
            new TestWebHostEnvironment("Production"));

        var response = controller.GetCentralWarehouseAccounts();

        Assert.IsType<NotFoundResult>(response.Result);
    }

    [Fact]
    public void CentralWarehouseQuickLoginEndpoint_IsUnavailableWhenFeatureFlagIsOff()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();
        var controller = new DemoLoginController(
            new DemoLoginService(null!, null!, null!, configuration),
            new TestWebHostEnvironment("Development"));

        var response = controller.GetCentralWarehouseAccounts();

        Assert.IsType<NotFoundResult>(response.Result);
    }

    private static async Task<AuthHarness> CreateAuthHarnessAsync()
    {
        var signingKey = Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        var bootstrapKey = Convert.ToBase64String(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:SigningKey"] = signingKey,
                ["Authentication:Jwt:Issuer"] = "CommercialWms.Tests",
                ["Authentication:Jwt:Audience"] = "CommercialWms.Tests",
                ["Authentication:BootstrapKey"] = bootstrapKey
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddDbContext<CommercialWmsDbContext>(options =>
            options.UseInMemoryDatabase($"AuthControllerTests-{Guid.NewGuid():N}"));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<CommercialWmsDbContext>()
            .AddSignInManager();
        var provider = services.BuildServiceProvider();
        var dbContext = provider.GetRequiredService<CommercialWmsDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
        var contextAccessor = provider.GetRequiredService<IHttpContextAccessor>();
        contextAccessor.HttpContext = new DefaultHttpContext { RequestServices = provider };
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var controller = new AuthController(
            dbContext,
            userManager,
            provider.GetRequiredService<SignInManager<ApplicationUser>>(),
            configuration,
            new FunctionalPermissionAuthorizationService(dbContext));
        return new AuthHarness(
            provider,
            dbContext,
            userManager,
            controller,
            signingKey,
            bootstrapKey);
    }

    private sealed class AuthHarness(
        ServiceProvider provider,
        CommercialWmsDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        AuthController controller,
        string signingKey,
        string bootstrapKey) : IDisposable
    {
        public ServiceProvider Provider { get; } = provider;
        public CommercialWmsDbContext DbContext { get; } = dbContext;
        public UserManager<ApplicationUser> UserManager { get; } = userManager;
        public AuthController Controller { get; } = controller;
        public string SigningKey { get; } = signingKey;
        public string BootstrapKey { get; } = bootstrapKey;

        public void Dispose()
        {
            Provider.Dispose();
        }
    }

    private sealed record DemoProfile(
        string Key,
        string? SystemRole,
        int? WarehouseId,
        string? AssignmentRole);

    private sealed class TestWebHostEnvironment(string environmentName) : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "CommercialWms.Api.Tests";
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = environmentName;
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
