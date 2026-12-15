using System.Security.Claims;
using System.Data;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class SystemAdminProvisioningService(
    CommercialWmsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    IConfiguration configuration)
{
    private const string RequiredMigration = "20261205015724_P1AuthWarehouseAdministration";
    private const string UserName = "VanCoAdmin";

    public async Task ProvisionAsync(CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsSqlServer())
        {
            throw new InvalidOperationException("SystemAdmin provisioning requires SQL Server.");
        }

        var connection = new SqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        if (!string.Equals(connection.DataSource, @"localhost\SQL2022", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(connection.InitialCatalog, "WareHouse", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "SystemAdmin provisioning is restricted to SQL Server localhost\\SQL2022, database WareHouse.");
        }

        var appliedMigrations = await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken);
        if (!appliedMigrations.Contains(RequiredMigration, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"SystemAdmin provisioning requires migration {RequiredMigration}. Apply approved migrations manually; the application will not apply migrations.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var assignedSystemAdmins = await (
            from userRole in dbContext.UserRoles
            join role in dbContext.Roles on userRole.RoleId equals role.Id
            where role.Name == SystemRoles.SystemAdmin
            select userRole.UserId)
            .ToListAsync(cancellationToken);
        var existingUser = await userManager.FindByNameAsync(UserName);

        if (existingUser is not null)
        {
            var roles = await userManager.GetRolesAsync(existingUser);
            if (!existingUser.IsActive
                || existingUser.EmployeeId.HasValue
                || !string.Equals(existingUser.UserName, UserName, StringComparison.Ordinal)
                || roles.Count != 1
                || !roles.Contains(SystemRoles.SystemAdmin, StringComparer.Ordinal)
                || assignedSystemAdmins.Count != 1
                || assignedSystemAdmins[0] != existingUser.Id)
            {
                throw new InvalidOperationException(
                    "An account named VanCoAdmin already exists in an unexpected or unsafe state; no account or role was changed.");
            }

            if (await roleManager.FindByNameAsync(SystemRoles.VanCoTester) is null)
            {
                EnsureSucceeded(
                    await roleManager.CreateAsync(new IdentityRole<int>(SystemRoles.VanCoTester)),
                    "The VanCoTester role could not be created");
            }

            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (assignedSystemAdmins.Count != 0)
        {
            throw new InvalidOperationException(
                "A SystemAdmin assignment already exists for a different account; provisioning was stopped.");
        }

        var password = configuration["Authentication:SystemAdmin:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Set Authentication:SystemAdmin:Password using a protected environment configuration or User Secrets before provisioning.");
        }

        if (await roleManager.FindByNameAsync(SystemRoles.SystemAdmin) is null)
        {
            EnsureSucceeded(
                await roleManager.CreateAsync(new IdentityRole<int>(SystemRoles.SystemAdmin)),
                "The SystemAdmin role could not be created");
        }
        if (await roleManager.FindByNameAsync(SystemRoles.VanCoTester) is null)
        {
            EnsureSucceeded(
                await roleManager.CreateAsync(new IdentityRole<int>(SystemRoles.VanCoTester)),
                "The VanCoTester role could not be created");
        }

        var user = new ApplicationUser
        {
            UserName = UserName,
            Email = "vancoadmin@commercialwms.invalid",
            IsActive = true,
            LockoutEnabled = true
        };
        EnsureSucceeded(
            await userManager.CreateAsync(user, password),
            "The VanCoAdmin account could not be created");
        EnsureSucceeded(
            await userManager.AddToRoleAsync(user, SystemRoles.SystemAdmin),
            "The SystemAdmin role could not be assigned to VanCoAdmin");

        var actor = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "SystemAdminProvisioning"),
            new Claim(ClaimTypes.Name, "SystemAdminProvisioning")
        ],
        "SystemAdminProvisioning"));
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            actor,
            "Provision",
            "ApplicationUser",
            user.Id.ToString(),
            null,
            new
            {
                user.UserName,
                user.EmployeeId,
                SystemRole = SystemRoles.SystemAdmin,
                user.IsActive
            }));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{message}: {string.Join(" ", result.Errors.Select(error => error.Description))}");
        }
    }
}
