using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Middleware;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;

var applicationArguments = new List<string>();
var provisionDemoLogins = false;
var provisionSystemAdmin = false;
var provisionCentralWarehouseAccounts = false;
string? confirmedDatabase = null;
string? confirmedSystemAdminDatabase = null;
string? confirmedCentralWarehouseDatabase = null;
for (var index = 0; index < args.Length; index++)
{
    if (args[index] == "--provision-demo-logins")
    {
        if (provisionDemoLogins)
        {
            throw new ArgumentException("The demo-login provision command may only be specified once.");
        }

        provisionDemoLogins = true;
        continue;
    }

    if (args[index] == "--confirm-demo-database")
    {
        if (confirmedDatabase is not null || index + 1 >= args.Length)
        {
            throw new ArgumentException(
                "Specify --confirm-demo-database WareHouse exactly once with the provision command.");
        }

        confirmedDatabase = args[++index];
        continue;
    }

    if (args[index] == "--provision-system-admin")
    {
        if (provisionSystemAdmin)
        {
            throw new ArgumentException("The SystemAdmin provision command may only be specified once.");
        }

        provisionSystemAdmin = true;
        continue;
    }

    if (args[index] == "--confirm-system-admin-database")
    {
        if (confirmedSystemAdminDatabase is not null || index + 1 >= args.Length)
        {
            throw new ArgumentException(
                "Specify --confirm-system-admin-database WareHouse exactly once with the SystemAdmin provision command.");
        }

        confirmedSystemAdminDatabase = args[++index];
        continue;
    }

    if (args[index] == "--provision-central-warehouse-accounts")
    {
        if (provisionCentralWarehouseAccounts)
        {
            throw new ArgumentException("Central-warehouse account provisioning may only be specified once.");
        }

        provisionCentralWarehouseAccounts = true;
        continue;
    }

    if (args[index] == "--confirm-central-warehouse-database")
    {
        if (confirmedCentralWarehouseDatabase is not null || index + 1 >= args.Length)
        {
            throw new ArgumentException(
                "Specify --confirm-central-warehouse-database WareHouse exactly once with the provision command.");
        }

        confirmedCentralWarehouseDatabase = args[++index];
        continue;
    }

    applicationArguments.Add(args[index]);
}

if (confirmedDatabase is not null && !provisionDemoLogins)
{
    throw new ArgumentException("--confirm-demo-database requires --provision-demo-logins.");
}

if (provisionDemoLogins && !string.Equals(confirmedDatabase, "WareHouse", StringComparison.Ordinal))
{
    throw new ArgumentException(
        "Provisioning requires the explicit confirmation --confirm-demo-database WareHouse.");
}
if (confirmedSystemAdminDatabase is not null && !provisionSystemAdmin)
{
    throw new ArgumentException("--confirm-system-admin-database requires --provision-system-admin.");
}
if (provisionSystemAdmin && !string.Equals(confirmedSystemAdminDatabase, "WareHouse", StringComparison.Ordinal))
{
    throw new ArgumentException(
        "SystemAdmin provisioning requires the explicit confirmation --confirm-system-admin-database WareHouse.");
}
if (confirmedCentralWarehouseDatabase is not null && !provisionCentralWarehouseAccounts)
{
    throw new ArgumentException(
        "--confirm-central-warehouse-database requires --provision-central-warehouse-accounts.");
}
if (provisionCentralWarehouseAccounts
    && !string.Equals(confirmedCentralWarehouseDatabase, "WareHouse", StringComparison.Ordinal))
{
    throw new ArgumentException(
        "Central-warehouse account provisioning requires --confirm-central-warehouse-database WareHouse.");
}
if ((provisionDemoLogins ? 1 : 0)
    + (provisionSystemAdmin ? 1 : 0)
    + (provisionCentralWarehouseAccounts ? 1 : 0) > 1)
{
    throw new ArgumentException("Only one provisioning command may be specified at a time.");
}

var builder = WebApplication.CreateBuilder(applicationArguments.ToArray());
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<DemoLoginService>(optional: true);
}

var connectionString = builder.Configuration.GetConnectionString("CommercialWms")
    ?? throw new InvalidOperationException("Connection string 'CommercialWms' is not configured.");
if (provisionDemoLogins)
{
    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Demo accounts can only be provisioned in Development.");
    }
    var sqlConnection = new SqlConnectionStringBuilder(connectionString);
    if (!string.Equals(sqlConnection.DataSource, @"localhost\SQL2022", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(sqlConnection.InitialCatalog, "WareHouse", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "Provisioning is restricted to SQL Server localhost\\SQL2022, database WareHouse.");
    }

    Console.WriteLine("Confirmed demo-login provisioning target: SQL Server localhost\\SQL2022, database WareHouse.");
}
if (provisionSystemAdmin)
{
    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("SystemAdmin provisioning is restricted to Development.");
    }

    var sqlConnection = new SqlConnectionStringBuilder(connectionString);
    if (!string.Equals(sqlConnection.DataSource, @"localhost\SQL2022", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(sqlConnection.InitialCatalog, "WareHouse", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "SystemAdmin provisioning is restricted to SQL Server localhost\\SQL2022, database WareHouse.");
    }

    Console.WriteLine("Confirmed SystemAdmin provisioning target: SQL Server localhost\\SQL2022, database WareHouse.");
}
if (provisionCentralWarehouseAccounts)
{
    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Central-warehouse test accounts can only be provisioned in Development.");
    }

    var sqlConnection = new SqlConnectionStringBuilder(connectionString);
    if (!string.Equals(sqlConnection.DataSource, @"localhost\SQL2022", StringComparison.OrdinalIgnoreCase)
        || !string.Equals(sqlConnection.InitialCatalog, "WareHouse", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "Provisioning is restricted to SQL Server localhost\\SQL2022, database WareHouse.");
    }

    Console.WriteLine(
        "Confirmed central-warehouse account provisioning target: SQL Server localhost\\SQL2022, database WareHouse.");
}

var jwtSigningKey = builder.Configuration["Authentication:Jwt:SigningKey"];
if (string.IsNullOrWhiteSpace(jwtSigningKey) || Encoding.UTF8.GetByteCount(jwtSigningKey) < 32)
{
    throw new InvalidOperationException(
        "Set Authentication:Jwt:SigningKey to a secret containing at least 32 UTF-8 bytes.");
}
var jwtIssuer = builder.Configuration["Authentication:Jwt:Issuer"] ?? "CommercialWms";
var jwtAudience = builder.Configuration["Authentication:Jwt:Audience"] ?? "CommercialWms.Web";
var bootstrapKey = builder.Configuration["Authentication:BootstrapKey"];
if (!string.IsNullOrWhiteSpace(bootstrapKey) && Encoding.UTF8.GetByteCount(bootstrapKey) < 32)
{
    throw new InvalidOperationException(
        "Authentication:BootstrapKey must contain at least 32 UTF-8 bytes when configured.");
}

builder.Services.AddDbContext<CommercialWmsDbContext>(options => options.UseSqlServer(connectionString));
builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole<int>>()
    .AddEntityFrameworkStores<CommercialWmsDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!int.TryParse(userId, out var parsedUserId))
                {
                    context.Fail("The access token has no valid user identifier.");
                    return;
                }

                using var scope = context.HttpContext.RequestServices.CreateScope();
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var dbContext = scope.ServiceProvider.GetRequiredService<CommercialWmsDbContext>();
                var user = await userManager.FindByIdAsync(parsedUserId.ToString());
                if (user is null || !user.IsActive)
                {
                    context.Fail("The user account is unavailable.");
                    return;
                }
                if (context.Principal?.Identity is not ClaimsIdentity identity)
                {
                    context.Fail("The access token identity is invalid.");
                    return;
                }

                foreach (var employeeClaim in identity.FindAll("employee_id").ToArray())
                {
                    identity.RemoveClaim(employeeClaim);
                }
                if (user.EmployeeId.HasValue)
                {
                    var employeeIsActive = await dbContext.Employees.AsNoTracking().AnyAsync(
                        employee => employee.EmployeeId == user.EmployeeId.Value && employee.IsActive,
                        context.HttpContext.RequestAborted);
                    if (!employeeIsActive)
                    {
                        context.Fail("The linked employee account is unavailable.");
                        return;
                    }

                    identity.AddClaim(new Claim(
                        "employee_id",
                        user.EmployeeId.Value.ToString()));
                }

                foreach (var roleClaim in identity.FindAll(ClaimTypes.Role).ToArray())
                {
                    identity.RemoveClaim(roleClaim);
                }
                var roles = await userManager.GetRolesAsync(user);
                if (roles.Contains(SystemRoles.VanCoTester, StringComparer.Ordinal) && roles.Count != 1)
                {
                    context.Fail("The VanCoTester role must not be combined with any other system role.");
                    return;
                }
                if (string.Equals(user.UserName, "VanCoAdmin", StringComparison.OrdinalIgnoreCase)
                    && (roles.Count != 1 || !roles.Contains(SystemRoles.SystemAdmin, StringComparer.Ordinal)))
                {
                    context.Fail("The VanCoAdmin identity must have only the SystemAdmin role.");
                    return;
                }
                if (roles.Contains(SystemRoles.SystemAdmin, StringComparer.Ordinal))
                {
                    if (!string.Equals(user.UserName, "VanCoAdmin", StringComparison.Ordinal)
                        || roles.Count != 1)
                    {
                        context.Fail("The SystemAdmin identity is reserved for the single VanCoAdmin account.");
                        return;
                    }

                    var assignedSystemAdmins = await (
                        from userRole in dbContext.UserRoles.AsNoTracking()
                        join role in dbContext.Roles.AsNoTracking()
                            on userRole.RoleId equals role.Id
                        where role.Name == SystemRoles.SystemAdmin
                        select userRole.UserId)
                        .ToListAsync(context.HttpContext.RequestAborted);
                    if (assignedSystemAdmins.Count != 1 || assignedSystemAdmins[0] != user.Id)
                    {
                        context.Fail("The SystemAdmin role is assigned to an unexpected number of accounts.");
                        return;
                    }
                }

                foreach (var role in roles)
                {
                    identity.AddClaim(new Claim(ClaimTypes.Role, role));
                }

                foreach (var warehouseClaim in identity.FindAll("warehouse_scope").ToArray())
                {
                    identity.RemoveClaim(warehouseClaim);
                }
                if (user.EmployeeId.HasValue)
                {
                    var today = DateOnly.FromDateTime(DateTime.UtcNow);
                    var activeScopes = await (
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
                        select new { assignment.WarehouseId, assignment.AssignmentRole })
                        .ToListAsync(context.HttpContext.RequestAborted);

                    foreach (var assignment in activeScopes)
                    {
                        identity.AddClaim(new Claim(
                            "warehouse_scope",
                            $"{assignment.WarehouseId}:{assignment.AssignmentRole}"));
                    }
                }
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IReceivingService, ReceivingService>();
builder.Services.AddScoped<IOutboundService, OutboundService>();
builder.Services.AddScoped<IExternalDispatchService, ExternalDispatchService>();
builder.Services.AddScoped<IReportsService, ReportsService>();
builder.Services.AddScoped<IRequestsService, RequestsService>();
builder.Services.AddScoped<WarehouseScopeAuthorizationService>();
builder.Services.AddScoped<FunctionalPermissionAuthorizationService>();
builder.Services.AddScoped<DemoLoginService>();
builder.Services.AddScoped<SystemAdminProvisioningService>();
builder.Services.AddScoped<CentralWarehouseAccountProvisioningService>();

var app = builder.Build();

if (provisionDemoLogins)
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider
        .GetRequiredService<DemoLoginService>()
        .ProvisionAsync(CancellationToken.None);
    Console.WriteLine("Demo login accounts provisioned successfully. Passwords are stored as Identity hashes.");
    return;
}
if (provisionSystemAdmin)
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider
        .GetRequiredService<SystemAdminProvisioningService>()
        .ProvisionAsync(CancellationToken.None);
    Console.WriteLine("SystemAdmin provisioning validated/completed; no other roles were assigned.");
    return;
}
if (provisionCentralWarehouseAccounts)
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider
        .GetRequiredService<CentralWarehouseAccountProvisioningService>()
        .ProvisionAsync(CancellationToken.None);
    Console.WriteLine("Central warehouse test accounts provisioned; Identity stores password hashes only.");
    return;
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseMiddleware<ApiRoleBoundaryMiddleware>();
app.UseAuthorization();
app.UseMiddleware<FunctionalPermissionMiddleware>();

app.MapControllers();

await app.RunAsync();
