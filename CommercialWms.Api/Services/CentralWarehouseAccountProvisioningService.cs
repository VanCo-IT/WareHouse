using System.Data;
using System.Security.Claims;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class CentralWarehouseAccountProvisioningService(
    CommercialWmsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration)
{
    private const string RequiredMigration = "20261205015724_P1AuthWarehouseAdministration";
    private const int CentralWarehouseId = 6;
    private const string CentralWarehouseCode = "DEMO-WH-CENTRAL";

    private static readonly AccountDefinition[] Accounts =
    [
        new(
            "NVKhoTong",
            "nvkhotong@commercialwms.invalid",
            "TEST-CENTRAL-STAFF",
            "Nhân viên kho tổng (kiểm thử)",
            WarehouseAssignmentRoles.Staff,
            "WarehouseTestAccounts:NVKhoTong:Password"),
        new(
            "QLKhoTong",
            "qlkhotong@commercialwms.invalid",
            "TEST-CENTRAL-MANAGER",
            "Quản lý kho tổng (kiểm thử)",
            WarehouseAssignmentRoles.Manager,
            "WarehouseTestAccounts:QLKhoTong:Password")
    ];

    public async Task ProvisionAsync(CancellationToken cancellationToken)
    {
        if (!dbContext.Database.IsSqlServer())
        {
            throw new InvalidOperationException("Central warehouse account provisioning requires SQL Server.");
        }

        var connection = new SqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        if (!string.Equals(connection.DataSource, @"localhost\SQL2022", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(connection.InitialCatalog, "WareHouse", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Provisioning is restricted to SQL Server localhost\\SQL2022, database WareHouse.");
        }

        var appliedMigrations = await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken);
        if (!appliedMigrations.Contains(RequiredMigration, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Account provisioning requires migration {RequiredMigration}.");
        }

        var warehouse = await dbContext.Warehouses.SingleOrDefaultAsync(
            item => item.WarehouseId == CentralWarehouseId
                && item.WarehouseCode == CentralWarehouseCode
                && item.WarehouseType == WarehouseTypes.Central
                && item.IsActive,
            cancellationToken)
            ?? throw new InvalidOperationException(
                $"Active central warehouse {CentralWarehouseCode} (ID {CentralWarehouseId}) was not found; no account was changed.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        foreach (var account in Accounts)
        {
            await EnsureAccountAsync(account, warehouse.WarehouseId, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ValidatePasswordAsync(AccountDefinition definition)
    {
        var password = configuration[definition.PasswordSetting];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                $"Set {definition.PasswordSetting} using User Secrets or a protected environment variable.");
        }

        var candidate = new ApplicationUser { UserName = definition.UserName };
        foreach (var validator in userManager.PasswordValidators)
        {
            var result = await validator.ValidateAsync(userManager, candidate, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"The configured initial password for {definition.UserName} does not meet Identity requirements: {string.Join(" ", result.Errors.Select(error => error.Description))}");
            }
        }
    }

    private async Task EnsureAccountAsync(
        AccountDefinition definition,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByNameAsync(definition.UserName);
        if (user is not null && !user.IsActive)
        {
            throw new InvalidOperationException(
                $"Existing account {definition.UserName} is inactive; it was not changed.");
        }

        Employee? employee = user?.EmployeeId is int linkedEmployeeId
            ? await dbContext.Employees.SingleOrDefaultAsync(
                item => item.EmployeeId == linkedEmployeeId,
                cancellationToken)
            : null;
        employee ??= await dbContext.Employees.SingleOrDefaultAsync(
            item => item.EmployeeCode == definition.EmployeeCode,
            cancellationToken);

        if (employee is not null
            && (!employee.IsActive
                || !string.Equals(employee.EmployeeCode, definition.EmployeeCode, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"The employee link for {definition.UserName} is inactive or unexpected; it was not changed.");
        }

        if (employee is null)
        {
            employee = new Employee
            {
                EmployeeCode = definition.EmployeeCode,
                FullName = definition.FullName,
                Email = definition.Email,
                JobTitle = definition.FullName,
                IsActive = true
            };
            dbContext.Employees.Add(employee);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (user is not null && user.EmployeeId.HasValue && user.EmployeeId != employee.EmployeeId)
        {
            throw new InvalidOperationException(
                $"Existing account {definition.UserName} is linked to another employee; it was not changed.");
        }

        if (await dbContext.ApplicationUsers.AnyAsync(
                item => item.EmployeeId == employee.EmployeeId && (user == null || item.Id != user.Id),
                cancellationToken))
        {
            throw new InvalidOperationException(
                $"Employee {definition.EmployeeCode} is already linked to another account.");
        }

        var existingRoles = user is null
            ? []
            : await userManager.GetRolesAsync(user);
        if (existingRoles.Count != 0)
        {
            throw new InvalidOperationException(
                $"Existing account {definition.UserName} has system roles; no role assignments were changed.");
        }

        if (user is null)
        {
            await ValidatePasswordAsync(definition);
            user = new ApplicationUser
            {
                UserName = definition.UserName,
                Email = definition.Email,
                EmailConfirmed = true,
                EmployeeId = employee.EmployeeId,
                IsActive = true,
                LockoutEnabled = true
            };
            var password = configuration[definition.PasswordSetting]!;
            var result = await userManager.CreateAsync(user, password);
            EnsureSucceeded(result, $"Could not create account {definition.UserName}");
            AddProvisioningAudit("Create", "ApplicationUser", user.Id.ToString(), null, new
            {
                user.UserName,
                user.EmployeeId,
                WarehouseId = warehouseId,
                AssignmentRole = definition.AssignmentRole
            });
        }
        else if (!user.EmployeeId.HasValue)
        {
            user.EmployeeId = employee.EmployeeId;
            EnsureSucceeded(
                await userManager.UpdateAsync(user),
                $"Could not link employee to account {definition.UserName}");
        }

        var assignments = await dbContext.WarehouseEmployees
            .Where(item => item.EmployeeId == employee.EmployeeId && item.AssignedTo == null)
            .ToListAsync(cancellationToken);
        if (assignments.Any(item =>
                item.WarehouseId != warehouseId
                || !string.Equals(item.AssignmentRole, definition.AssignmentRole, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"Employee {definition.EmployeeCode} already has a different active warehouse assignment.");
        }
        if (assignments.Count > 1)
        {
            throw new InvalidOperationException(
                $"Employee {definition.EmployeeCode} has multiple active warehouse assignments.");
        }
        if (definition.AssignmentRole == WarehouseAssignmentRoles.Manager
            && await dbContext.WarehouseEmployees.AnyAsync(
                item => item.WarehouseId == warehouseId
                    && item.AssignmentRole == WarehouseAssignmentRoles.Manager
                    && item.AssignedTo == null
                    && item.EmployeeId != employee.EmployeeId,
                cancellationToken))
        {
            throw new InvalidOperationException("The central warehouse already has another active manager.");
        }

        if (assignments.Count == 0)
        {
            dbContext.WarehouseEmployees.Add(new WarehouseEmployee
            {
                WarehouseId = warehouseId,
                EmployeeId = employee.EmployeeId,
                AssignmentRole = definition.AssignmentRole,
                AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow)
            });
            AddProvisioningAudit(
                "Assign",
                "WarehouseEmployee",
                $"{warehouseId}:{employee.EmployeeId}",
                null,
                new { WarehouseId = warehouseId, employee.EmployeeId, definition.AssignmentRole });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private void AddProvisioningAudit(
        string action,
        string entityName,
        string entityId,
        object? oldValues,
        object? newValues)
    {
        var actor = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "CentralWarehouseAccountProvisioning"),
            new Claim(ClaimTypes.Name, "CentralWarehouseAccountProvisioning")
        ], "CentralWarehouseAccountProvisioning"));
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            actor,
            action,
            entityName,
            entityId,
            oldValues,
            newValues));
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{message}: {string.Join(" ", result.Errors.Select(error => error.Description))}");
        }
    }

    private sealed record AccountDefinition(
        string UserName,
        string Email,
        string EmployeeCode,
        string FullName,
        string AssignmentRole,
        string PasswordSetting);
}
