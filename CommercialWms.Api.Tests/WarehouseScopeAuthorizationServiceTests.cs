using System.Security.Claims;
using System.Reflection;
using CommercialWms.Api.Contracts.Inventory;
using CommercialWms.Api.Contracts.Outbound;
using CommercialWms.Api.Contracts.Receiving;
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
    public async Task ReceivingAndOutboundControllers_AllowAssignedRolesAndRejectWrongRolesInScope()
    {
        await using var context = CreateContext();
        context.GoodsReceipts.Add(new GoodsReceipt
        {
            GoodsReceiptId = 10,
            ReceiptNumber = "GR-SCOPE",
            PurchaseOrderId = 100,
            WarehouseId = 1,
            ReceivedAt = DateTime.UtcNow,
            Status = "Draft"
        });
        context.Deliveries.Add(new Delivery
        {
            DeliveryId = 20,
            DeliveryNumber = "DL-SCOPE",
            SalesOrderId = 200,
            WarehouseId = 1,
            Status = "Picking"
        });
        await context.SaveChangesAsync();

        var authorization = new WarehouseScopeAuthorizationService(context);

        var receivingService = DispatchProxy.Create<IReceivingService, ReceivingServiceProbeProxy>();
        var receivingProbe = (ReceivingServiceProbeProxy)(object)receivingService;
        var receivingController = new ReceivingController(receivingService, authorization);
        SetUser(receivingController, CreateUser(
            "1:Staff",
            userId: "staff-user",
            userName: "warehouse-staff",
            employeeId: 7));
        var checkInResult = await receivingController.SaveCheckIn(
            10,
            new GoodsReceiptCheckInRequest { Lines = [] },
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(checkInResult.Result);
        Assert.True(receivingProbe.WasCalled);
        var receivingActor = Assert.IsType<AuditActor>(receivingProbe.Arguments![^1]);
        Assert.Equal("staff-user", receivingActor.UserId);
        Assert.Equal(7, receivingActor.EmployeeId);

        SetUser(receivingController, CreateUser(
            "1:Manager",
            userId: "manager-user",
            userName: "warehouse-manager",
            employeeId: 6));
        var managerCheckInResult = await receivingController.SaveCheckIn(
            10,
            new GoodsReceiptCheckInRequest { Lines = [] },
            CancellationToken.None);

        Assert.IsType<NotFoundResult>(managerCheckInResult.Result);
        Assert.Equal(1, receivingProbe.CallCount);

        var deniedReceivingService = DispatchProxy.Create<IReceivingService, ReceivingServiceProbeProxy>();
        var deniedReceivingProbe = (ReceivingServiceProbeProxy)(object)deniedReceivingService;
        var deniedReceivingController = new ReceivingController(deniedReceivingService, authorization);
        SetUser(deniedReceivingController, CreateUser(
            "1:QualityControl",
            userId: "qc-user",
            userName: "warehouse-qc",
            employeeId: 8));
        var deniedCheckInResult = await deniedReceivingController.SaveCheckIn(
            10,
            new GoodsReceiptCheckInRequest { Lines = [] },
            CancellationToken.None);

        Assert.IsType<NotFoundResult>(deniedCheckInResult.Result);
        Assert.False(deniedReceivingProbe.WasCalled);

        var outboundService = DispatchProxy.Create<IOutboundService, OutboundServiceProbeProxy>();
        var outboundProbe = (OutboundServiceProbeProxy)(object)outboundService;
        var outboundController = new OutboundController(outboundService, authorization);
        SetUser(outboundController, CreateUser(
            "1:QualityControl",
            userId: "qc-user",
            userName: "warehouse-qc",
            employeeId: 8));
        var inspectionResult = await outboundController.SaveDeliveryQualityInspection(
            20,
            new SaveOutboundDeliveryQualityInspectionRequest(null, null, []),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(inspectionResult.Result);
        Assert.True(outboundProbe.WasCalled);
        var outboundActor = Assert.IsType<AuditActor>(outboundProbe.Arguments![^1]);
        Assert.Equal("qc-user", outboundActor.UserId);
        Assert.Equal(8, outboundActor.EmployeeId);

        var deniedOutboundService = DispatchProxy.Create<IOutboundService, OutboundServiceProbeProxy>();
        var deniedOutboundProbe = (OutboundServiceProbeProxy)(object)deniedOutboundService;
        var deniedOutboundController = new OutboundController(deniedOutboundService, authorization);
        SetUser(deniedOutboundController, CreateUser(
            "1:Staff",
            userId: "staff-user",
            userName: "warehouse-staff",
            employeeId: 7));
        var deniedInspectionResult = await deniedOutboundController.SaveDeliveryQualityInspection(
            20,
            new SaveOutboundDeliveryQualityInspectionRequest(null, null, []),
            CancellationToken.None);

        Assert.IsType<NotFoundResult>(deniedInspectionResult.Result);
        Assert.False(deniedOutboundProbe.WasCalled);
    }

    [Fact]
    public async Task ReceivingController_EnforcesStaffSubmissionAndManagerApprovalRoles()
    {
        await using var context = CreateContext();
        context.GoodsReceipts.Add(new GoodsReceipt
        {
            GoodsReceiptId = 50,
            ReceiptNumber = "GR-APPROVAL",
            PurchaseOrderId = 500,
            WarehouseId = 1,
            ReceivedAt = DateTime.UtcNow,
            Status = "PendingApproval"
        });
        await context.SaveChangesAsync();

        var service = DispatchProxy.Create<IReceivingService, ReceivingServiceProbeProxy>();
        var probe = (ReceivingServiceProbeProxy)(object)service;
        var controller = new ReceivingController(
            service,
            new WarehouseScopeAuthorizationService(context));

        SetUser(controller, CreateUser("1:Staff", employeeId: 7));
        var submitted = await controller.SubmitGoodsReceipt(50, CancellationToken.None);
        Assert.IsType<OkObjectResult>(submitted.Result);
        Assert.Equal(nameof(IReceivingService.SubmitGoodsReceiptAsync), probe.MethodName);

        var staffApproval = await controller.ConfirmGoodsReceipt(
            50,
            new ConfirmGoodsReceiptRequest { Putaway = [] },
            CancellationToken.None);
        Assert.IsType<NotFoundResult>(staffApproval.Result);
        var staffCheckIn = await controller.SaveCheckIn(
            50,
            new GoodsReceiptCheckInRequest { Lines = [] },
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(staffCheckIn.Result);
        var staffRejection = await controller.ReturnGoodsReceipt(
            50,
            new RejectGoodsReceiptRequest { Reason = "Correction needed" },
            CancellationToken.None);
        Assert.IsType<NotFoundResult>(staffRejection.Result);
        Assert.Equal(2, probe.CallCount);

        SetUser(controller, CreateUser("1:Manager", employeeId: 8));
        var managerSubmit = await controller.SubmitGoodsReceipt(50, CancellationToken.None);
        Assert.IsType<NotFoundResult>(managerSubmit.Result);
        var managerCheckIn = await controller.SaveCheckIn(
            50,
            new GoodsReceiptCheckInRequest { Lines = [] },
            CancellationToken.None);
        Assert.IsType<NotFoundResult>(managerCheckIn.Result);
        var returned = await controller.ReturnGoodsReceipt(
            50,
            new RejectGoodsReceiptRequest { Reason = "Correction needed" },
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(returned.Result);
        Assert.Equal(nameof(IReceivingService.ReturnGoodsReceiptAsync), probe.MethodName);
        var approved = await controller.ConfirmGoodsReceipt(
            50,
            new ConfirmGoodsReceiptRequest { Putaway = [] },
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(approved.Result);
        Assert.Equal(nameof(IReceivingService.ConfirmGoodsReceiptAsync), probe.MethodName);
        Assert.Equal(4, probe.CallCount);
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

    private static ClaimsPrincipal CreateUser(
        string? warehouseScope = null,
        string[]? roles = null,
        string? userId = null,
        string? userName = null,
        int? employeeId = null)
    {
        var claims = new List<Claim>();
        if (warehouseScope is not null)
        {
            claims.Add(new Claim("warehouse_scope", warehouseScope));
        }

        if (userId is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        }

        if (userName is not null)
        {
            claims.Add(new Claim(ClaimTypes.Name, userName));
        }

        if (employeeId.HasValue)
        {
            claims.Add(new Claim("employee_id", employeeId.Value.ToString()));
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

    public class ReceivingServiceProbeProxy : DispatchProxy
    {
        public bool WasCalled { get; private set; }
        public int CallCount { get; private set; }
        public object?[]? Arguments { get; private set; }
        public string? MethodName { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            WasCalled = true;
            CallCount++;
            MethodName = targetMethod?.Name;
            Arguments = args;
            return Task.FromResult<GoodsReceiptResponse>(null!);
        }
    }

    public class OutboundServiceProbeProxy : DispatchProxy
    {
        public bool WasCalled { get; private set; }
        public int CallCount { get; private set; }
        public object?[]? Arguments { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            WasCalled = true;
            CallCount++;
            Arguments = args;
            return Task.FromResult<OutboundDeliveryResponse>(null!);
        }
    }
}
