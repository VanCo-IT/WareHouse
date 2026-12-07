using CommercialWms.Api.Contracts.Warehouses;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class AdminWarehouseControllerTests
{
    [Fact]
    public async Task UpdateHierarchy_BranchRequiresCentralParent()
    {
        await using var context = await CreateContextAsync();
        context.Warehouses.AddRange(
            Warehouse(1, WarehouseTypes.Branch),
            Warehouse(2, WarehouseTypes.Unclassified));
        await context.SaveChangesAsync();
        var controller = CreateController(context);

        var result = await controller.UpdateHierarchy(
            1,
            new WarehouseHierarchyUpdateRequest
            {
                WarehouseType = WarehouseTypes.Branch,
                ParentWarehouseId = 2
            },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        var branch = await context.Warehouses.SingleAsync(item => item.WarehouseId == 1);
        Assert.Equal(WarehouseTypes.Branch, branch.WarehouseType);
        Assert.Null(branch.ParentWarehouseId);
    }

    [Fact]
    public async Task UpdateHierarchy_BranchWithCentralParentIsSaved()
    {
        await using var context = await CreateContextAsync();
        context.Warehouses.AddRange(
            Warehouse(1, WarehouseTypes.Unclassified),
            Warehouse(2, WarehouseTypes.Central));
        await context.SaveChangesAsync();
        var controller = CreateController(context);

        var result = await controller.UpdateHierarchy(
            1,
            new WarehouseHierarchyUpdateRequest
            {
                WarehouseType = WarehouseTypes.Branch,
                ParentWarehouseId = 2
            },
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        var branch = await context.Warehouses.SingleAsync(item => item.WarehouseId == 1);
        Assert.Equal(WarehouseTypes.Branch, branch.WarehouseType);
        Assert.Equal(2, branch.ParentWarehouseId);
    }

    [Fact]
    public async Task CreateAssignment_RejectsSecondActiveWarehouseManager()
    {
        await using var context = await CreateContextAsync();
        context.Warehouses.Add(Warehouse(1, WarehouseTypes.Central));
        context.Employees.AddRange(Employee(1), Employee(2));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseEmployeeId = 1,
            WarehouseId = 1,
            EmployeeId = 1,
            AssignmentRole = WarehouseAssignmentRoles.Manager,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        await context.SaveChangesAsync();
        var controller = CreateController(context);

        var result = await controller.CreateAssignment(
            1,
            new WarehouseAssignmentCreateRequest
            {
                EmployeeId = 2,
                AssignmentRole = WarehouseAssignmentRoles.Manager,
                AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow)
            },
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Single(await context.WarehouseEmployees.ToListAsync());
    }

    [Fact]
    public async Task CreateAssignment_RejectsInactiveEmployee()
    {
        await using var context = await CreateContextAsync();
        context.Warehouses.Add(Warehouse(1, WarehouseTypes.Central));
        var employee = Employee(1);
        employee.IsActive = false;
        context.Employees.Add(employee);
        await context.SaveChangesAsync();
        var controller = CreateController(context);

        var result = await controller.CreateAssignment(
            1,
            new WarehouseAssignmentCreateRequest
            {
                EmployeeId = 1,
                AssignmentRole = WarehouseAssignmentRoles.Staff,
                AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow)
            },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await context.WarehouseEmployees.ToListAsync());
    }

    private static async Task<CommercialWmsDbContext> CreateContextAsync()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"AdminWarehouseTests-{Guid.NewGuid():N}")
            .Options;
        var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private static AdminWarehousesController CreateController(CommercialWmsDbContext context)
    {
        var controller = new AdminWarehousesController(context);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Name, "admin")],
                    "test"))
            }
        };
        return controller;
    }

    private static Warehouse Warehouse(int id, string type) => new()
    {
        WarehouseId = id,
        WarehouseCode = $"WH-{id:000}",
        WarehouseName = $"Warehouse {id}",
        Address = "Address",
        WarehouseType = type
    };

    private static Employee Employee(int id) => new()
    {
        EmployeeId = id,
        EmployeeCode = $"EMP-{id:000}",
        FullName = $"Employee {id}"
    };
}
