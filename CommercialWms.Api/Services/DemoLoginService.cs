using CommercialWms.Api.Contracts.Auth;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.Data.SqlClient;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class DemoLoginService(
    CommercialWmsDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<int>> roleManager,
    IConfiguration configuration)
{
    private const string RequiredMigration = "20261205015724_P1AuthWarehouseAdministration";
    private const string DongNaiWarehouseCode = "DEMO-QUICK-WH-DNI";
    private const string HanoiWarehouseCode = "DEMO-QUICK-WH-HAN";
    private const string CentralWarehouseCode = "DEMO-WH-CENTRAL";
    private const string ReservedSystemAdminUserName = "VanCoAdmin";
    private const string SystemAdminLabel = "VanCoAdmin";

    private static readonly (string UserName, string PasswordSetting)[] CentralWarehouseQuickAccounts =
    [
        ("NVKhoTong", "WarehouseTestAccounts:NVKhoTong:Password"),
        ("QLKhoTong", "WarehouseTestAccounts:QLKhoTong:Password")
    ];

    private static readonly DemoAccountDefinition[] Definitions =
    [
        new("Administrator", "Quản trị viên", SystemRoles.Admin, null, null, "DEMO-ADMIN"),
        new("DongNaiManager", "Quản lý kho Đồng Nai", null, WarehouseAssignmentRoles.Manager, DongNaiWarehouseCode, "DEMO-MANAGER-DNI"),
        new("QualityControl", "Kiểm soát chất lượng", null, WarehouseAssignmentRoles.QualityControl, DongNaiWarehouseCode, "DEMO-QC"),
        new("WarehouseStaff", "Nhân viên kho", null, WarehouseAssignmentRoles.Staff, HanoiWarehouseCode, "DEMO-STAFF")
    ];

    public bool IsEnabled =>
        configuration.GetValue<bool>("DemoLogin:Enabled");

    public bool IsCentralWarehouseQuickLoginEnabled =>
        configuration.GetValue<bool>("WarehouseQuickLogin:Enabled");

    public async Task ProvisionAsync(CancellationToken cancellationToken)
    {
        if (!IsEnabled)
        {
            throw new InvalidOperationException(
                "DemoLogin:Enabled must be true in Development User Secrets before provisioning.");
        }

        if (!dbContext.Database.IsSqlServer())
        {
            throw new InvalidOperationException("Demo accounts can only be provisioned to SQL Server.");
        }

        var sqlConnection = new SqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        if (!string.Equals(sqlConnection.DataSource, @"localhost\SQL2022", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(sqlConnection.InitialCatalog, "WareHouse", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Demo accounts may only be provisioned to SQL Server localhost\\SQL2022, database WareHouse.");
        }

        var appliedMigrations = await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken);
        if (!appliedMigrations.Contains(RequiredMigration, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Demo accounts require migration {RequiredMigration}. Apply approved migrations manually; the application will not apply migrations.");
        }

        await ValidateSettingsAsync(cancellationToken);
        foreach (var role in Definitions
            .Where(definition => definition.SystemRole is not null)
            .Select(definition => definition.SystemRole!)
            .Distinct(StringComparer.Ordinal))
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                throw new InvalidOperationException(
                    $"Required Identity role '{role}' does not exist. Apply the approved role seed before provisioning.");
            }
        }

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken)
            : null;
        await EnsureDemoWarehousesAsync(cancellationToken);
        foreach (var definition in Definitions)
        {
            await EnsureAccountAsync(definition, cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }

    public IReadOnlyList<DemoLoginAccountResponse> GetConfiguredAccounts()
    {
        var accounts = Definitions.Select(definition =>
        {
            var userName = configuration[$"DemoLogin:Accounts:{definition.ConfigurationKey}:UserName"]?.Trim();
            var password = configuration[$"DemoLogin:Accounts:{definition.ConfigurationKey}:Password"];
            return new DemoLoginAccountResponse(definition.Label, userName ?? string.Empty, password ?? string.Empty);
        })
            .Where(account => !string.IsNullOrWhiteSpace(account.UserName)
                && !string.IsNullOrEmpty(account.Password))
            .ToList();

        var systemAdminPassword = configuration["Authentication:SystemAdmin:Password"];
        if (!string.IsNullOrWhiteSpace(systemAdminPassword))
        {
            accounts.Insert(0, new DemoLoginAccountResponse(
                SystemAdminLabel,
                ReservedSystemAdminUserName,
                systemAdminPassword));
        }

        return accounts.ToArray();
    }

    public IReadOnlyList<DemoLoginAccountResponse> GetCentralWarehouseQuickAccounts() =>
        CentralWarehouseQuickAccounts
            .Select(account => new DemoLoginAccountResponse(
                account.UserName,
                account.UserName,
                configuration[account.PasswordSetting] ?? string.Empty))
            .Where(account => !string.IsNullOrEmpty(account.Password))
            .ToArray();

    private async Task EnsureDemoWarehousesAsync(CancellationToken cancellationToken)
    {
        var central = await dbContext.Warehouses
            .SingleOrDefaultAsync(item => item.WarehouseType == WarehouseTypes.Central, cancellationToken);
        if (central is null)
        {
            if (await dbContext.Warehouses.AnyAsync(
                    item => item.WarehouseCode == CentralWarehouseCode,
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Warehouse code {CentralWarehouseCode} exists but is not classified as an active central warehouse.");
            }
            central = new Warehouse
            {
                WarehouseType = WarehouseTypes.Central,
                WarehouseCode = CentralWarehouseCode,
                WarehouseName = "Kho tổng Demo",
                Address = "Demo"
            };
            dbContext.Warehouses.Add(central);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (!central.IsActive)
        {
            throw new InvalidOperationException("The configured central warehouse is inactive.");
        }

        await EnsureBranchWarehouseAsync(
            DongNaiWarehouseCode,
            "Kho Đồng Nai",
            central.WarehouseId,
            cancellationToken);
        await EnsureBranchWarehouseAsync(
            HanoiWarehouseCode,
            "Kho Hà Nội",
            central.WarehouseId,
            cancellationToken);
    }

    private async Task ValidateSettingsAsync(CancellationToken cancellationToken)
    {
        var configuredNames = new List<string>(Definitions.Length);
        foreach (var definition in Definitions)
        {
            var userName = RequiredSetting(definition, "UserName");
            var password = RequiredSetting(definition, "Password");
            if (!new EmailAddressAttribute().IsValid(userName))
            {
                throw new InvalidOperationException(
                    $"Demo username for {definition.ConfigurationKey} must be a valid email address.");
            }
            if (string.Equals(userName, ReservedSystemAdminUserName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"The username '{ReservedSystemAdminUserName}' is reserved for SystemAdmin and cannot be used by demo accounts.");
            }

            if (password.Length < 12)
            {
                throw new InvalidOperationException(
                    $"Demo password for {definition.ConfigurationKey} must contain at least 12 characters.");
            }

            configuredNames.Add(userName);
            var existingUser = await userManager.FindByNameAsync(userName);
            if (existingUser is not null)
            {
                if (!existingUser.IsActive)
                {
                    throw new InvalidOperationException(
                        $"Configured demo user '{userName}' already exists but is inactive; it was not changed.");
                }

                if (!await userManager.CheckPasswordAsync(existingUser, password))
                {
                    throw new InvalidOperationException(
                        $"Configured password does not match existing demo user '{userName}'; the password was not changed.");
                }

                var existingRoles = await userManager.GetRolesAsync(existingUser);
                if (definition.SystemRole is null
                    ? existingRoles.Count > 0
                    : existingRoles.Any(role => !string.Equals(
                        role,
                        definition.SystemRole,
                        StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        $"Existing demo user '{userName}' has unexpected system roles; no role assignments were changed.");
                }

                continue;
            }

            var candidate = new ApplicationUser { UserName = userName, Email = userName };
            foreach (var validator in userManager.PasswordValidators)
            {
                var result = await validator.ValidateAsync(userManager, candidate, password);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Configured password for {definition.ConfigurationKey} does not meet Identity requirements: {string.Join(" ", result.Errors.Select(error => error.Description))}");
                }
            }
        }

        if (configuredNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != configuredNames.Count)
        {
            throw new InvalidOperationException("Each demo account must use a distinct username.");
        }
    }

    private async Task EnsureBranchWarehouseAsync(
        string code,
        string name,
        int centralWarehouseId,
        CancellationToken cancellationToken)
    {
        var warehouse = await dbContext.Warehouses.SingleOrDefaultAsync(
            item => item.WarehouseCode == code || item.WarehouseName == name,
            cancellationToken);
        if (warehouse is not null)
        {
            if (!warehouse.IsActive
                || warehouse.WarehouseType != WarehouseTypes.Branch
                || warehouse.ParentWarehouseId != centralWarehouseId)
            {
                throw new InvalidOperationException(
                    $"Existing demo warehouse {code} is inactive or is not a branch of the configured central warehouse; it was not changed.");
            }

            return;
        }

        dbContext.Warehouses.Add(new Warehouse
        {
            WarehouseType = WarehouseTypes.Branch,
            ParentWarehouseId = centralWarehouseId,
            WarehouseCode = code,
            WarehouseName = name,
            Address = "Demo"
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureAccountAsync(
        DemoAccountDefinition definition,
        CancellationToken cancellationToken)
    {
        var userName = RequiredSetting(definition, "UserName");
        var password = RequiredSetting(definition, "Password");
        if (!new EmailAddressAttribute().IsValid(userName))
        {
            throw new InvalidOperationException(
                $"Demo username for {definition.ConfigurationKey} must be a valid email address.");
        }

        if (password.Length < 12)
        {
            throw new InvalidOperationException(
                $"Demo password for {definition.ConfigurationKey} must contain at least 12 characters.");
        }

        var user = await userManager.FindByNameAsync(userName);
        if (user is not null && !user.IsActive)
        {
            throw new InvalidOperationException(
                $"Configured demo user '{userName}' already exists but is inactive; it was not changed.");
        }
        if (user is not null && !await userManager.CheckPasswordAsync(user, password))
        {
            throw new InvalidOperationException(
                $"Configured password does not match existing demo user '{userName}'; the password was not changed.");
        }

        int? employeeId = null;
        if (definition.AssignmentRole is not null)
        {
            var warehouseCode = definition.WarehouseCode
                ?? RequiredSetting(definition, "WarehouseCode");
            var warehouse = await dbContext.Warehouses.SingleOrDefaultAsync(
                item => item.WarehouseCode == warehouseCode && item.IsActive,
                cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Warehouse '{warehouseCode}' for demo user {definition.ConfigurationKey} does not exist.");
            var employee = await GetOrCreateEmployeeAsync(
                definition,
                user,
                userName,
                cancellationToken);
            employeeId = employee.EmployeeId;
            if (!string.Equals(employee.EmployeeCode, definition.EmployeeCode, StringComparison.Ordinal))
            {
                var existingAssignment = await dbContext.WarehouseEmployees.AnyAsync(
                    item => item.WarehouseId == warehouse.WarehouseId
                        && item.EmployeeId == employeeId
                        && item.AssignedTo == null
                        && item.AssignmentRole == definition.AssignmentRole,
                    cancellationToken);
                if (!existingAssignment)
                {
                    throw new InvalidOperationException(
                        $"Employee for demo account '{userName}' already exists with another code and no matching assignment; it was not changed.");
                }
            }
            if (await dbContext.ApplicationUsers.AnyAsync(
                    item => item.EmployeeId == employeeId
                        && (user == null || item.Id != user.Id),
                    cancellationToken))
            {
                throw new InvalidOperationException(
                    $"Employee {employeeId} is already linked to another account; no duplicate account was created.");
            }

            if (user is null)
            {
                user = new ApplicationUser
                {
                    UserName = userName,
                    Email = userName.Contains('@') ? userName : null,
                    EmailConfirmed = true,
                    EmployeeId = employeeId,
                    IsActive = true
                };
                var result = await userManager.CreateAsync(user, password);
                EnsureSucceeded(result, $"Could not create demo account {definition.ConfigurationKey}");
            }
            else if (!user.EmployeeId.HasValue)
            {
                user.EmployeeId = employeeId;
                var result = await userManager.UpdateAsync(user);
                EnsureSucceeded(result, $"Could not link employee to demo account {definition.ConfigurationKey}");
            }
            else if (user.EmployeeId != employeeId)
            {
                throw new InvalidOperationException(
                    $"Demo account '{userName}' is linked to a different employee; the link was not changed.");
            }

            await EnsureWarehouseAssignmentAsync(
                warehouse.WarehouseId,
                employeeId.Value,
                definition.AssignmentRole,
                cancellationToken);
        }
        else if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = userName,
                Email = userName.Contains('@') ? userName : null,
                EmailConfirmed = true,
                IsActive = true
            };
            var result = await userManager.CreateAsync(user, password);
            EnsureSucceeded(result, $"Could not create demo account {definition.ConfigurationKey}");
        }

        if (definition.SystemRole is not null)
        {
            if (!await userManager.IsInRoleAsync(user!, definition.SystemRole))
            {
                var roleResult = await userManager.AddToRoleAsync(user!, definition.SystemRole);
                EnsureSucceeded(roleResult, $"Could not assign role {definition.SystemRole}");
            }
        }
    }

    private async Task<Employee> GetOrCreateEmployeeAsync(
        DemoAccountDefinition definition,
        ApplicationUser? user,
        string userName,
        CancellationToken cancellationToken)
    {
        Employee? employee = null;
        if (user?.EmployeeId is int linkedEmployeeId)
        {
            employee = await dbContext.Employees.SingleOrDefaultAsync(
                item => item.EmployeeId == linkedEmployeeId,
                cancellationToken);
        }

        employee ??= await dbContext.Employees.SingleOrDefaultAsync(
            item => item.EmployeeCode == definition.EmployeeCode,
            cancellationToken);
        employee ??= await dbContext.Employees.SingleOrDefaultAsync(
            item => item.Email == userName,
            cancellationToken);

        if (employee is not null)
        {
            if (!employee.IsActive)
            {
                throw new InvalidOperationException(
                    $"Employee for demo account {definition.ConfigurationKey} is inactive; it was not changed.");
            }

            return employee;
        }

        employee = new Employee
        {
            EmployeeCode = definition.EmployeeCode,
            FullName = definition.Label,
            Email = userName.Contains('@') ? userName : null,
            JobTitle = definition.Label,
            IsActive = true
        };
        dbContext.Employees.Add(employee);
        await dbContext.SaveChangesAsync(cancellationToken);
        return employee;
    }

    private async Task EnsureWarehouseAssignmentAsync(
        int warehouseId,
        int employeeId,
        string assignmentRole,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.WarehouseEmployees.SingleOrDefaultAsync(
            item => item.WarehouseId == warehouseId
                && item.EmployeeId == employeeId
                && item.AssignedTo == null,
            cancellationToken);
        if (existing is not null)
        {
            if (!string.Equals(existing.AssignmentRole, assignmentRole, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Existing active assignment for employee {employeeId} has a different role and was not changed.");
            }

            return;
        }

        if (assignmentRole == WarehouseAssignmentRoles.Manager
            && await dbContext.WarehouseEmployees.AnyAsync(
                item => item.WarehouseId == warehouseId
                    && item.AssignmentRole == WarehouseAssignmentRoles.Manager
                    && item.AssignedTo == null,
                cancellationToken))
        {
            throw new InvalidOperationException(
                $"Warehouse {warehouseId} already has an active manager; no assignment was changed.");
        }

        dbContext.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = warehouseId,
            EmployeeId = employeeId,
            AssignmentRole = assignmentRole,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow)
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private string RequiredSetting(DemoAccountDefinition definition, string key)
    {
        var value = configuration[$"DemoLogin:Accounts:{definition.ConfigurationKey}:{key}"]?.Trim();
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException(
                $"DemoLogin:Accounts:{definition.ConfigurationKey}:{key} must be configured outside source control.")
            : value;
    }

    private static void EnsureSucceeded(IdentityResult result, string message)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"{message}: {string.Join(" ", result.Errors.Select(error => error.Description))}");
        }
    }

    private sealed record DemoAccountDefinition(
        string ConfigurationKey,
        string Label,
        string? SystemRole,
        string? AssignmentRole,
        string? WarehouseCode,
        string EmployeeCode);
}
