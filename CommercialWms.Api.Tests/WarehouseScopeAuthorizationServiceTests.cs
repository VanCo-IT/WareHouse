using System.Security.Claims;
using System.Reflection;
using CommercialWms.Api.Contracts.Inventory;
using CommercialWms.Api.Contracts.Outbound;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class WarehouseScopeAuthorizationServiceTests
{
    [Fact]
    public async Task WarehouseA_CannotReadOrMutateWarehouseBReceiptsOrDeliveries()
    {
        await using var context = CreateContext();
        context.GoodsReceipts.AddRange(
            new GoodsReceipt
            {
                GoodsReceiptId = 10,
                ReceiptNumber = "GR-A",
                PurchaseOrderId = 100,
                WarehouseId = 1,
                ReceivedAt = DateTime.UtcNow,
                Status = "Draft"
            },
            new GoodsReceipt
            {
                GoodsReceiptId = 20,
                ReceiptNumber = "GR-B",
                PurchaseOrderId = 200,
                WarehouseId = 2,
                ReceivedAt = DateTime.UtcNow,
                Status = "Draft"
            });
        context.Deliveries.AddRange(
            new Delivery
            {
                DeliveryId = 30,
                DeliveryNumber = "DL-A",
                SalesOrderId = 300,
                WarehouseId = 1,
                Status = "Draft"
            },
            new Delivery
            {
                DeliveryId = 40,
                DeliveryNumber = "DL-B",
                SalesOrderId = 400,
                WarehouseId = 2,
                Status = "Draft"
            });
        await context.SaveChangesAsync();

        var authorization = new WarehouseScopeAuthorizationService(context);
        var warehouseAStaff = CreateUser("1:Staff");

        Assert.True(await authorization.CanAccessReceiptAsync(
            warehouseAStaff,
            10,
            CancellationToken.None));
        Assert.False(await authorization.CanAccessReceiptAsync(
            warehouseAStaff,
            20,
            CancellationToken.None));
        Assert.False(await authorization.CanAccessReceiptAsync(
            warehouseAStaff,
            20,
            CancellationToken.None,
            WarehouseAssignmentRoles.Manager));

        Assert.True(await authorization.CanAccessDeliveryAsync(
            warehouseAStaff,
            30,
            CancellationToken.None,
            WarehouseAssignmentRoles.Staff));
        Assert.False(await authorization.CanAccessDeliveryAsync(
            warehouseAStaff,
            40,
            CancellationToken.None));
        Assert.False(await authorization.CanAccessDeliveryAsync(
            warehouseAStaff,
            40,
            CancellationToken.None,
            WarehouseAssignmentRoles.Manager));
    }

    [Fact]
    public async Task WarehouseAManager_CannotAdjustOrTransferStockInWarehouseB()
    {
        await using var context = CreateContext();
        AddWarehouseBin(context, 1, 1);
        AddWarehouseBin(context, 2, 2);
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 5,
            LotCode = "LOT-5",
            ProductId = 1,
            ManufacturerId = 1,
            CountryId = 1,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var authorization = new WarehouseScopeAuthorizationService(context);
        var warehouseAManager = CreateUser("1:Manager");

        Assert.False(await authorization.CanAccessBinAsync(
            warehouseAManager,
            2,
            CancellationToken.None));
        Assert.False(await authorization.CanAccessStockAdjustmentAsync(
            warehouseAManager,
            5,
            2,
            CancellationToken.None));
        Assert.False(await authorization.CanAccessTransferAsync(
            warehouseAManager,
            1,
            2,
            CancellationToken.None));
        Assert.True(await authorization.CanAccessTransferAsync(
            warehouseAManager,
            1,
            1,
            CancellationToken.None));
    }

    [Fact]
    public async Task Admin_CanAccessResourcesAcrossWarehouses()
    {
        await using var context = CreateContext();
        context.GoodsReceipts.Add(new GoodsReceipt
        {
            GoodsReceiptId = 20,
            ReceiptNumber = "GR-B",
            PurchaseOrderId = 200,
            WarehouseId = 2,
            ReceivedAt = DateTime.UtcNow,
            Status = "Draft"
        });
        context.Deliveries.Add(new Delivery
        {
            DeliveryId = 40,
            DeliveryNumber = "DL-B",
            SalesOrderId = 400,
            WarehouseId = 2,
            Status = "Shipped"
        });
        await context.SaveChangesAsync();

        var authorization = new WarehouseScopeAuthorizationService(context);
        var admin = CreateUser(roles: [SystemRoles.Admin]);

        Assert.True(await authorization.CanAccessReceiptAsync(admin, 20, CancellationToken.None));
        Assert.True(await authorization.CanAccessDeliveryAsync(admin, 40, CancellationToken.None));
    }

    [Fact]
    public void DemoAssignmentRoles_AreLimitedToTheirWarehouseResponsibility()
    {
        using var context = CreateContext();
        var authorization = new WarehouseScopeAuthorizationService(context);
        var manager = CreateUser("10:Manager");
        var staff = CreateUser("10:Staff");
        var qualityControl = CreateUser("10:QualityControl");
        var admin = CreateUser(roles: [SystemRoles.Admin]);

        Assert.True(authorization.HasWarehouseRole(manager, 10, WarehouseAssignmentRoles.Manager));
        Assert.False(authorization.HasWarehouseRole(manager, 10, WarehouseAssignmentRoles.Staff));
        Assert.False(authorization.HasWarehouseRole(manager, 11, WarehouseAssignmentRoles.Manager));

        Assert.True(authorization.HasWarehouseRole(staff, 10, WarehouseAssignmentRoles.Staff));
        Assert.False(authorization.HasWarehouseRole(staff, 10, WarehouseAssignmentRoles.Manager));
        Assert.False(authorization.HasWarehouseRole(staff, 11, WarehouseAssignmentRoles.Staff));

        Assert.True(authorization.HasWarehouseRole(
            qualityControl,
            10,
            WarehouseAssignmentRoles.QualityControl));
        Assert.False(authorization.HasWarehouseRole(
            qualityControl,
            10,
            WarehouseAssignmentRoles.Manager));
        Assert.False(authorization.HasWarehouseRole(
            qualityControl,
            11,
            WarehouseAssignmentRoles.QualityControl));

        Assert.True(authorization.IsAdmin(admin));
        Assert.True(authorization.HasWarehouseRole(admin, 11, WarehouseAssignmentRoles.Manager));
        Assert.False(authorization.IsAdmin(manager));
        Assert.False(authorization.IsAdmin(staff));
        Assert.False(authorization.IsAdmin(qualityControl));
    }

    [Fact]
    public async Task WarehouseA_CannotReadReceiptOrMutateWarehouseBInventoryThroughControllers()
    {
        await using var context = CreateContext();
        context.GoodsReceipts.Add(new GoodsReceipt
        {
            GoodsReceiptId = 20,
            ReceiptNumber = "GR-B",
            PurchaseOrderId = 200,
            WarehouseId = 2,
            ReceivedAt = DateTime.UtcNow,
            Status = "Draft"
        });
        context.Deliveries.Add(new Delivery
        {
            DeliveryId = 40,
            DeliveryNumber = "DL-B",
            SalesOrderId = 400,
            WarehouseId = 2,
            Status = "Shipped"
        });
        AddWarehouseBin(context, 2, 2);
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 5,
            LotCode = "LOT-5",
            ProductId = 1,
            ManufacturerId = 1,
            CountryId = 1,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var receivingService = DispatchProxy.Create<IReceivingService, UnusedServiceProxy>();
        var receivingProxy = (UnusedServiceProxy)(object)receivingService;
        var receivingController = new ReceivingController(
            receivingService,
            new WarehouseScopeAuthorizationService(context));
        SetUser(receivingController, CreateUser("1:Staff"));

        var receiptResult = await receivingController.GetGoodsReceipt(20, CancellationToken.None);

        Assert.IsType<NotFoundResult>(receiptResult.Result);
        Assert.False(receivingProxy.WasCalled);

        var outboundService = DispatchProxy.Create<IOutboundService, UnusedServiceProxy>();
        var outboundProxy = (UnusedServiceProxy)(object)outboundService;
        var outboundController = new OutboundController(
            outboundService,
            new WarehouseScopeAuthorizationService(context));
        SetUser(outboundController, CreateUser("1:Staff"));

        var deliveryResult = await outboundController.MarkDelivered(40, CancellationToken.None);

        Assert.IsType<NotFoundResult>(deliveryResult.Result);
        Assert.False(outboundProxy.WasCalled);

        var inventoryService = DispatchProxy.Create<IInventoryService, UnusedServiceProxy>();
        var inventoryProxy = (UnusedServiceProxy)(object)inventoryService;
        var inventoryController = new InventoryController(
            inventoryService,
            new WarehouseScopeAuthorizationService(context));
        SetUser(inventoryController, CreateUser("1:Manager"));

        var adjustmentResult = await inventoryController.CreateAdjustment(
            new CreateInventoryAdjustmentRequest
            {
                LotId = 5,
                BinId = 2,
                QuantityChange = 1,
                Reason = "Cross-warehouse attempt"
            },
            CancellationToken.None);

        Assert.IsType<ForbidResult>(adjustmentResult.Result);
        Assert.False(inventoryProxy.WasCalled);
    }

    private static CommercialWmsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new CommercialWmsDbContext(options);
    }

    private static ClaimsPrincipal CreateUser(string? warehouseScope = null, string[]? roles = null)
    {
        var claims = new List<Claim>();
        if (warehouseScope is not null)
        {
            claims.Add(new Claim("warehouse_scope", warehouseScope));
        }

        if (roles is not null)
        {
            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static void AddWarehouseBin(CommercialWmsDbContext context, int binId, int warehouseId)
    {
        var suffix = warehouseId.ToString();
        context.Warehouses.Add(new Warehouse
        {
            WarehouseId = warehouseId,
            WarehouseCode = $"WH-{suffix}",
            WarehouseName = $"Warehouse {suffix}",
            Address = "Test",
            IsActive = true
        });
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = warehouseId,
            WarehouseId = warehouseId,
            ZoneCode = $"Z{suffix}",
            ZoneName = $"Zone {suffix}"
        });
        context.WarehouseAisles.Add(new WarehouseAisle
        {
            AisleId = warehouseId,
            ZoneId = warehouseId,
            AisleCode = $"A{suffix}"
        });
        context.WarehouseRacks.Add(new WarehouseRack
        {
            RackId = warehouseId,
            AisleId = warehouseId,
            RackCode = $"R{suffix}"
        });
        context.WarehouseShelves.Add(new WarehouseShelf
        {
            ShelfId = warehouseId,
            RackId = warehouseId,
            ShelfCode = $"S{suffix}"
        });
        context.WarehouseBins.Add(new WarehouseBin
        {
            BinId = binId,
            ShelfId = warehouseId,
            BinCode = $"B{suffix}",
            IsActive = true
        });
    }

    private static void SetUser(ControllerBase controller, ClaimsPrincipal user)
    {
        var httpContext = new DefaultHttpContext { User = user };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
    }

    public class UnusedServiceProxy : DispatchProxy
    {
        public bool WasCalled { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            WasCalled = true;
            throw new InvalidOperationException($"Unexpected service call: {targetMethod?.Name}");
        }
    }
}
