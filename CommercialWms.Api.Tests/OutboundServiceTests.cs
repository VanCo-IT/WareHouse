using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using CommercialWms.Api.Contracts.Outbound;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class OutboundServiceTests
{
    [Fact]
    public async Task OrderAllocationAndShipment_ReserveThenIssueStockOnce()
    {
        await using var context = await CreateSeededContextAsync();
        context.Employees.Add(new Employee
        {
            EmployeeId = 7,
            EmployeeCode = "EMP-OUTBOUND-7",
            FullName = "Outbound Operator"
        });
        await context.SaveChangesAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 3);
        var actor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "42"),
            (ClaimTypes.Name, "outbound-operator"),
            ("employee_id", "7")));

        var reservedOrder = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                WarehouseId: 1,
                DeliveryAddressId: null,
                [new OutboundAllocationRequest(
                    order.Lines[0].SalesOrderDetailId,
                    LotId: 1,
                    BinId: 1,
                    Quantity: 3)]),
            CancellationToken.None,
            actor.EmployeeId,
            actor);

        Assert.Equal("Confirmed", reservedOrder.Status);
        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(6m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Equal(6m, (await context.StockReservations.SingleAsync()).ReservedQuantity);
        var delivery = Assert.Single(await context.Deliveries.ToListAsync());
        Assert.Equal("Draft", delivery.Status);

        await service.PrepareDeliveryAsync(delivery.DeliveryId, CancellationToken.None, actor.EmployeeId, actor);
        await SavePassingQualityInspectionAsync(
            service,
            context,
            delivery.DeliveryId,
            actor.EmployeeId,
            actor);
        var shipRequest = await CreateShipRequestAsync(context, delivery.DeliveryId);
        var shipped = await service.ShipDeliveryAsync(
            delivery.DeliveryId,
            shipRequest with { ShippedByEmployeeId = actor.EmployeeId },
            CancellationToken.None,
            actor);

        var balance = await context.InventoryBalances.SingleAsync();
        var reservation = await context.StockReservations.SingleAsync();
        var transaction = await context.InventoryTransactions.SingleAsync();
        Assert.Equal("Shipped", shipped.Status);
        Assert.Equal("Delivered", (await context.SalesOrders.SingleAsync()).Status);
        Assert.Equal(2m, balance.QuantityOnHand);
        Assert.Equal(0m, balance.QuantityReserved);
        Assert.Equal(0m, reservation.ReservedQuantity);
        Assert.Equal("Fulfilled", reservation.Status);
        Assert.Equal("Issue", transaction.TransactionType);
        Assert.Equal(-6m, transaction.QuantityChange);
        Assert.Equal("Delivery", transaction.ReferenceType);
        Assert.Equal(delivery.DeliveryId, transaction.ReferenceId);
        Assert.Equal(actor.EmployeeId, transaction.CreatedByEmployeeId);
        Assert.Equal(3m, shipped.Lines.Single().ActualShippedQuantity);
        var delivered = await service.MarkDeliveredAsync(
            delivery.DeliveryId,
            CancellationToken.None,
            actor.EmployeeId,
            actor);
        Assert.Equal("Delivered", delivered.Status);
        Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal(2m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);

        foreach (var action in new[]
                 {
                     "SalesOrderStockReserved",
                     "DeliveryPickingStarted",
                     "DeliveryQualityInspected",
                     "DeliveryShipped",
                     "DeliveryMarkedDelivered"
                 })
        {
            var audit = await context.AuditLogs.SingleAsync(item => item.ActionName == action);
            Assert.Equal(actor.EmployeeId, audit.EmployeeId);
            Assert.Equal(actor.UserId, GetAuditActorValue(audit.NewValues, "UserId"));
            Assert.Equal(1, GetAuditValue<int>(audit.NewValues, "WarehouseId"));
        }
    }

    [Fact]
    public async Task Shipment_ConvertsPackageQuantityToBaseUnitForReservationAndIssue()
    {
        await using var context = await CreateSeededContextAsync();
        context.Units.Add(new Unit { UnitId = 2, UnitCode = "EA", UnitName = "Each" });
        var packageUnit = await context.ProductUnits.SingleAsync();
        packageUnit.ConversionToBase = 10;
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 2,
            ProductId = 1,
            UnitId = 2,
            ConversionToBase = 1,
            IsBaseUnit = true
        });
        var balance = await context.InventoryBalances.SingleAsync();
        balance.QuantityOnHand = 20;
        await context.SaveChangesAsync();

        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 2);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None);
        Assert.Equal(20m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);

        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        await SavePassingQualityInspectionAsync(service, context, deliveryId);
        var result = await service.ShipDeliveryAsync(
            deliveryId,
            await CreateShipRequestAsync(context, deliveryId),
            CancellationToken.None);

        Assert.Equal(2m, result.Lines.Single().ActualShippedQuantity);
        Assert.Equal(0m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(-20m, (await context.InventoryTransactions.SingleAsync()).QuantityChange);
        var historyLine = await context.SalesOrderDetails.SingleAsync();
        Assert.Equal(2m, historyLine.Quantity);
        Assert.Equal(1, historyLine.UnitId);
    }

    [Fact]
    public async Task AllocationBeyondAvailableStock_IsRejectedWithoutReservationOrDelivery()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 5);

        var exception = await Record.ExceptionAsync(() => service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 5)]),
            CancellationToken.None));

        AssertOutboundError(exception, 409);
        var balance = await context.InventoryBalances.SingleAsync();
        Assert.Equal(8m, balance.QuantityOnHand);
        Assert.Equal(0m, balance.QuantityReserved);
        Assert.Empty(await context.StockReservations.ToListAsync());
        Assert.Empty(await context.Deliveries.ToListAsync());
    }

    [Fact]
    public async Task AllocationMustExactlyCoverUndeliveredOrderLine()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 3);

        var exception = await Record.ExceptionAsync(() => service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None));

        AssertOutboundError(exception, 400);
        Assert.Empty(await context.Deliveries.ToListAsync());
        Assert.Empty(await context.StockReservations.ToListAsync());
    }

    [Fact]
    public async Task CancellingUnshippedDelivery_ReleasesReservationWithoutChangingOnHand()
    {
        await using var context = await CreateSeededContextAsync();
        context.Employees.Add(new Employee
        {
            EmployeeId = 7,
            EmployeeCode = "EMP-OUTBOUND-CANCEL",
            FullName = "Outbound Manager"
        });
        await context.SaveChangesAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 3);
        var actor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "17"),
            (ClaimTypes.Name, "warehouse-manager"),
            ("employee_id", "7")));
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 3)]),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;

        var cancelled = await service.CancelDeliveryAsync(
            deliveryId,
            CancellationToken.None,
            actor.EmployeeId,
            actor);

        var balance = await context.InventoryBalances.SingleAsync();
        var reservation = await context.StockReservations.SingleAsync();
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal("Approved", (await context.SalesOrders.SingleAsync()).Status);
        Assert.Equal(8m, balance.QuantityOnHand);
        Assert.Equal(0m, balance.QuantityReserved);
        Assert.Equal(0m, reservation.ReservedQuantity);
        Assert.Equal("Released", reservation.Status);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        var audit = await context.AuditLogs.SingleAsync(item => item.ActionName == "DeliveryCancelled");
        Assert.Equal(actor.EmployeeId, audit.EmployeeId);
        Assert.Equal(actor.UserId, GetAuditActorValue(audit.NewValues, "UserId"));
        Assert.Equal(1, GetAuditValue<int>(audit.NewValues, "WarehouseId"));
    }

    [Fact]
    public async Task ShippedDeliveryCannotBeShippedTwice()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 2);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        await SavePassingQualityInspectionAsync(service, context, deliveryId);
        await service.ShipDeliveryAsync(
            deliveryId,
            await CreateShipRequestAsync(context, deliveryId),
            CancellationToken.None);

        var exception = await Record.ExceptionAsync(() => service.ShipDeliveryAsync(
            deliveryId,
            new ShipOutboundDeliveryRequest(null, [new ShipOutboundDeliveryLineRequest(1, 2)]),
            CancellationToken.None));

        AssertOutboundError(exception, 409);
        Assert.Equal(4m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Single(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task AllocationFromAnotherWarehouse_IsRejectedWithoutReservingStock()
    {
        await using var context = await CreateSeededContextAsync();
        context.Warehouses.Add(new Warehouse
        {
            WarehouseId = 2,
            WarehouseCode = "WH-OTHER",
            WarehouseName = "Other Test Warehouse",
            Address = "Isolated test data"
        });
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = 2,
            WarehouseId = 2,
            ZoneCode = "Z2",
            ZoneName = "Other Test Zone"
        });
        context.WarehouseAisles.Add(new WarehouseAisle { AisleId = 2, ZoneId = 2, AisleCode = "A2" });
        context.WarehouseRacks.Add(new WarehouseRack { RackId = 2, AisleId = 2, RackCode = "R2" });
        context.WarehouseShelves.Add(new WarehouseShelf { ShelfId = 2, RackId = 2, ShelfCode = "S2" });
        context.WarehouseBins.Add(new WarehouseBin
        {
            BinId = 2,
            ShelfId = 2,
            BinCode = "B2",
            IsActive = true
        });
        await context.SaveChangesAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 2);

        var exception = await Record.ExceptionAsync(() => service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                WarehouseId: 1,
                DeliveryAddressId: null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 2, 2)]),
            CancellationToken.None));

        AssertOutboundError(exception, 400);
        Assert.Equal(0m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Empty(await context.Deliveries.ToListAsync());
    }

    [Fact]
    public async Task DraftOrderCanBeCancelledWithoutInventoryChanges()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateOrderAsync(service, quantity: 2);

        var cancelled = await service.CancelOrderAsync(order.SalesOrderId, CancellationToken.None);

        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(0m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        var actions = await context.AuditLogs.Select(item => item.ActionName).ToListAsync();
        Assert.Contains("SalesOrderCreated", actions);
        Assert.Contains("SalesOrderCancelled", actions);
    }

    [Fact]
    public async Task DraftOrderMustBeApprovedBeforeStockCanBeReserved()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var unlinkedAdminActor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "1"),
            (ClaimTypes.Name, "admin-without-employee")));
        var order = await CreateOrderAsync(service, quantity: 2, auditActor: unlinkedAdminActor);

        var exception = await Record.ExceptionAsync(() => service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None));

        AssertOutboundError(exception, 409);
        Assert.Empty(await context.Deliveries.ToListAsync());
        Assert.Empty(await context.StockReservations.ToListAsync());
        context.Employees.Add(new Employee
        {
            EmployeeId = 7,
            EmployeeCode = "EMP-OUTBOUND-AUDIT",
            FullName = "Linked Audit Employee"
        });
        await context.SaveChangesAsync();
        var linkedManagerActor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "42"),
            (ClaimTypes.Name, "linked-manager"),
            ("employee_id", "7")));
        var approved = await service.ApproveOrderAsync(
            order.SalesOrderId,
            7,
            CancellationToken.None,
            linkedManagerActor);
        Assert.Equal("Approved", approved.Status);

        var createdAudit = await context.AuditLogs.SingleAsync(item => item.ActionName == "SalesOrderCreated");
        Assert.Null(createdAudit.EmployeeId);
        Assert.Equal("1", GetAuditActorValue(createdAudit.NewValues, "UserId"));
        Assert.Equal("admin-without-employee", GetAuditActorValue(createdAudit.NewValues, "UserName"));
        var approvedAudit = await context.AuditLogs.SingleAsync(item => item.ActionName == "SalesOrderApproved");
        Assert.Equal(7, approvedAudit.EmployeeId);
        Assert.Equal("42", GetAuditActorValue(approvedAudit.NewValues, "UserId"));
        Assert.Equal("linked-manager", GetAuditActorValue(approvedAudit.NewValues, "UserName"));
    }

    [Fact]
    public async Task FailedOutboundQualityInspection_BlocksIssuePosting()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 2);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        var deliveryDetail = await context.DeliveryDetails.SingleAsync();
        await service.SaveDeliveryQualityInspectionAsync(
            deliveryId,
            new SaveOutboundDeliveryQualityInspectionRequest(
                null,
                null,
                [new SaveOutboundDeliveryQualityCheckRequest(
                    deliveryDetail.DeliveryDetailId,
                    "Visual inspection",
                    "Fail",
                    "Damaged")]),
            CancellationToken.None);

        var shipRequest = await CreateShipRequestAsync(context, deliveryId);
        var exception = await Record.ExceptionAsync(() => service.ShipDeliveryAsync(
            deliveryId,
            shipRequest,
            CancellationToken.None));

        AssertOutboundError(exception, 409);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(4m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
    }

    [Fact]
    public async Task PartialShipment_IssuesActualQuantityAndKeepsRemainingOrderReservation()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 3);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 3)]),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        await SavePassingQualityInspectionAsync(service, context, deliveryId);
        var deliveryDetail = await context.DeliveryDetails.SingleAsync();

        var shipped = await service.ShipDeliveryAsync(
            deliveryId,
            new ShipOutboundDeliveryRequest(
                null,
                [new ShipOutboundDeliveryLineRequest(deliveryDetail.DeliveryDetailId, 1.5m)]),
            CancellationToken.None);

        Assert.Equal(1.5m, Assert.Single(shipped.Lines).ActualShippedQuantity);
        Assert.Equal("PartiallyDelivered", (await context.SalesOrders.SingleAsync()).Status);
        Assert.Equal(5m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(3m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Equal(3m, (await context.StockReservations.SingleAsync()).ReservedQuantity);
        Assert.Equal("Active", (await context.StockReservations.SingleAsync()).Status);
        Assert.Equal(-3m, (await context.InventoryTransactions.SingleAsync()).QuantityChange);

        var remainder = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 1.5m)]),
            CancellationToken.None);
        var remainderDeliveryId = Assert.Single(
            remainder.Deliveries,
            delivery => delivery.Status == "Draft").DeliveryId;
        await service.PrepareDeliveryAsync(remainderDeliveryId, CancellationToken.None);
        await SavePassingQualityInspectionAsync(service, context, remainderDeliveryId);
        await service.ShipDeliveryAsync(
            remainderDeliveryId,
            await CreateShipRequestAsync(context, remainderDeliveryId),
            CancellationToken.None);

        Assert.Equal("Delivered", (await context.SalesOrders.SingleAsync()).Status);
        Assert.Equal(2m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(0m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Equal(2, await context.InventoryTransactions.CountAsync());
    }

    [Fact]
    public async Task MixedQualityResults_ShipsPassingLineAndKeepsFailedLineReserved()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await service.CreateOrderAsync(
            new CreateOutboundOrderRequest(
                1,
                1,
                1,
                null,
                null,
                [
                    new CreateOutboundOrderLineRequest(1, 1, 1, 12.5m, 0),
                    new CreateOutboundOrderLineRequest(1, 1, 1, 12.5m, 0)
                ]),
            CancellationToken.None);
        order = await service.ApproveOrderAsync(order.SalesOrderId, null, CancellationToken.None);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                order.Lines.Select(line =>
                    new OutboundAllocationRequest(line.SalesOrderDetailId, 1, 1, 1)).ToArray()),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        var details = await context.DeliveryDetails.OrderBy(item => item.DeliveryDetailId).ToListAsync();
        await service.SaveDeliveryQualityInspectionAsync(
            deliveryId,
            new SaveOutboundDeliveryQualityInspectionRequest(
                null,
                null,
                [
                    new SaveOutboundDeliveryQualityCheckRequest(details[0].DeliveryDetailId, "Visual", "Pass", null),
                    new SaveOutboundDeliveryQualityCheckRequest(details[1].DeliveryDetailId, "Visual", "Fail", "Damaged")
                ]),
            CancellationToken.None);

        var shipped = await service.ShipDeliveryAsync(
            deliveryId,
            new ShipOutboundDeliveryRequest(
                null,
                [
                    new ShipOutboundDeliveryLineRequest(details[0].DeliveryDetailId, 1),
                    new ShipOutboundDeliveryLineRequest(details[1].DeliveryDetailId, 0)
                ]),
            CancellationToken.None);

        Assert.Equal(new decimal?[] { 1, 0 }, shipped.Lines.OrderBy(item => item.DeliveryDetailId)
            .Select(item => item.ActualShippedQuantity));
        Assert.Equal(6m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(2m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal("PartiallyDelivered", (await context.SalesOrders.SingleAsync()).Status);
    }

    [Fact]
    public async Task ActualShipmentAbovePlannedQuantity_IsRejectedWithoutPosting()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 2);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        await SavePassingQualityInspectionAsync(service, context, deliveryId);
        var detail = await context.DeliveryDetails.SingleAsync();

        var exception = await Record.ExceptionAsync(() => service.ShipDeliveryAsync(
            deliveryId,
            new ShipOutboundDeliveryRequest(
                null,
                [new ShipOutboundDeliveryLineRequest(detail.DeliveryDetailId, 2.001m)]),
            CancellationToken.None));

        AssertOutboundError(exception, 400);
        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(4m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task FailedQualityLineCannotBeShippedEvenWhenActualQuantityIsZeroForEveryLine()
    {
        await using var context = await CreateSeededContextAsync();
        var service = new OutboundService(context);
        var order = await CreateApprovedOrderAsync(service, quantity: 2);
        var confirmed = await service.ConfirmOrderAsync(
            order.SalesOrderId,
            new ConfirmOutboundOrderRequest(
                1,
                null,
                [new OutboundAllocationRequest(order.Lines[0].SalesOrderDetailId, 1, 1, 2)]),
            CancellationToken.None);
        var deliveryId = Assert.Single(confirmed.Deliveries).DeliveryId;
        await service.PrepareDeliveryAsync(deliveryId, CancellationToken.None);
        var detail = await context.DeliveryDetails.SingleAsync();
        await service.SaveDeliveryQualityInspectionAsync(
            deliveryId,
            new SaveOutboundDeliveryQualityInspectionRequest(
                null,
                null,
                [new SaveOutboundDeliveryQualityCheckRequest(detail.DeliveryDetailId, "Visual", "Fail", "Damaged")]),
            CancellationToken.None);

        var exception = await Record.ExceptionAsync(() => service.ShipDeliveryAsync(
            deliveryId,
            new ShipOutboundDeliveryRequest(
                null,
                [new ShipOutboundDeliveryLineRequest(detail.DeliveryDetailId, 0)]),
            CancellationToken.None));

        AssertOutboundError(exception, 409);
        Assert.Equal("Picking", (await context.Deliveries.SingleAsync()).Status);
        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(4m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task OptionsIncludeAddressesGroupedUnderActiveCustomer()
    {
        await using var context = await CreateSeededContextAsync();
        context.Customers.Add(new Customer
        {
            CustomerId = 2,
            CustomerCode = "CUS-INACTIVE",
            CustomerName = "Inactive Test Customer",
            CustomerTypeId = 1,
            IsActive = false
        });
        context.CustomerAddresses.AddRange(
            new CustomerAddress
            {
                AddressId = 1,
                CustomerId = 1,
                AddressLine = "Default address",
                IsDefault = true
            },
            new CustomerAddress
            {
                AddressId = 2,
                CustomerId = 1,
                AddressLine = "Other address"
            },
            new CustomerAddress
            {
                AddressId = 3,
                CustomerId = 2,
                AddressLine = "Inactive customer's address",
                IsDefault = true
            });
        await context.SaveChangesAsync();
        var service = new OutboundService(context);

        var options = await service.GetOptionsAsync(CancellationToken.None);

        var customer = Assert.Single(options.Customers);
        Assert.Equal(1, customer.CustomerId);
        Assert.Equal(2, customer.Addresses.Count);
        Assert.Equal("Default address", customer.Addresses[0].AddressLine);
        Assert.True(customer.Addresses[0].IsDefault);
        Assert.Equal(new[] { 1, 2 }, customer.Addresses.Select(address => address.AddressId));
    }

    private static async Task<OutboundOrderResponse> CreateOrderAsync(
        OutboundService service,
        decimal quantity,
        AuditActor? auditActor = null)
    {
        return await service.CreateOrderAsync(
            new CreateOutboundOrderRequest(
                CustomerId: 1,
                CurrencyId: 1,
                ExchangeRate: 1,
                CreatedByEmployeeId: null,
                Note: null,
                [new CreateOutboundOrderLineRequest(
                    ProductId: 1,
                    UnitId: 1,
                    Quantity: quantity,
                    UnitPrice: 12.5m,
                    DiscountAmount: 0)]),
            CancellationToken.None,
            auditActor);
    }

    private static ClaimsPrincipal CreatePrincipal(params (string Type, string Value)[] claims)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            claims.Select(claim => new Claim(claim.Type, claim.Value)),
            "Bearer"));
    }

    private static string? GetAuditActorValue(string? json, string propertyName)
    {
        using var document = JsonDocument.Parse(json!);
        return document.RootElement
            .GetProperty("Actor")
            .GetProperty(propertyName)
            .GetString();
    }

    private static T GetAuditValue<T>(string? json, string propertyName)
    {
        using var document = JsonDocument.Parse(json!);
        return document.RootElement
            .GetProperty("Values")
            .GetProperty(propertyName)
            .Deserialize<T>()!;
    }

    private static async Task<OutboundOrderResponse> CreateApprovedOrderAsync(
        OutboundService service,
        decimal quantity)
    {
        var order = await CreateOrderAsync(service, quantity);
        return await service.ApproveOrderAsync(order.SalesOrderId, null, CancellationToken.None);
    }

    private static async Task SavePassingQualityInspectionAsync(
        OutboundService service,
        CommercialWmsDbContext context,
        long deliveryId,
        int? inspectorEmployeeId = null,
        AuditActor? auditActor = null)
    {
        var details = await context.DeliveryDetails
            .Where(item => item.DeliveryId == deliveryId)
            .ToListAsync();
        await service.SaveDeliveryQualityInspectionAsync(
            deliveryId,
            new SaveOutboundDeliveryQualityInspectionRequest(
                inspectorEmployeeId,
                null,
                details.Select(item => new SaveOutboundDeliveryQualityCheckRequest(
                    item.DeliveryDetailId,
                    "Visual inspection",
                    "Pass",
                    null)).ToArray()),
            CancellationToken.None,
            auditActor);
    }

    private static async Task<ShipOutboundDeliveryRequest> CreateShipRequestAsync(
        CommercialWmsDbContext context,
        long deliveryId)
    {
        var lines = await context.DeliveryDetails
            .Where(item => item.DeliveryId == deliveryId)
            .Select(item => new ShipOutboundDeliveryLineRequest(item.DeliveryDetailId, item.Quantity))
            .ToListAsync();
        return new ShipOutboundDeliveryRequest(null, lines);
    }

    private static void AssertOutboundError(Exception? exception, int expectedStatusCode)
    {
        Assert.NotNull(exception);
        Assert.Equal("OutboundOperationException", exception.GetType().Name);
        var statusCode = exception.GetType()
            .GetProperty("StatusCode", BindingFlags.Public | BindingFlags.Instance)
            ?.GetValue(exception);
        Assert.Equal(expectedStatusCode, statusCode);
    }

    private static async Task<CommercialWmsDbContext> CreateSeededContextAsync()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"OutboundTests-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var context = new CommercialWmsDbContext(options);
        context.Customers.Add(new Customer
        {
            CustomerId = 1,
            CustomerCode = "CUS-TEST",
            CustomerName = "Isolated Test Customer",
            CustomerTypeId = 1
        });
        context.Currencies.Add(new Currency
        {
            CurrencyId = 1,
            CurrencyCode = "TST",
            CurrencyName = "Test Currency"
        });
        context.Units.Add(new Unit
        {
            UnitId = 1,
            UnitCode = "BOX",
            UnitName = "Box"
        });
        context.Products.Add(new Product
        {
            ProductId = 1,
            SKU = "SKU-OUTBOUND-TEST",
            ProductName = "Outbound Test Product",
            CategoryId = 1
        });
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 1,
            ProductId = 1,
            UnitId = 1,
            ConversionToBase = 2,
            IsBaseUnit = false
        });
        context.Warehouses.Add(new Warehouse
        {
            WarehouseId = 1,
            WarehouseCode = "WH-TEST",
            WarehouseName = "Isolated Test Warehouse",
            Address = "Isolated test data"
        });
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = 1,
            WarehouseId = 1,
            ZoneCode = "Z1",
            ZoneName = "Test Zone"
        });
        context.WarehouseAisles.Add(new WarehouseAisle { AisleId = 1, ZoneId = 1, AisleCode = "A1" });
        context.WarehouseRacks.Add(new WarehouseRack { RackId = 1, AisleId = 1, RackCode = "R1" });
        context.WarehouseShelves.Add(new WarehouseShelf { ShelfId = 1, RackId = 1, ShelfCode = "S1" });
        context.WarehouseBins.Add(new WarehouseBin
        {
            BinId = 1,
            ShelfId = 1,
            BinCode = "B1",
            IsActive = true
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 1,
            LotCode = "LOT-OUTBOUND-TEST",
            ProductId = 1,
            ManufacturerId = 1,
            CountryId = 1
        });
        context.InventoryBalances.Add(new InventoryBalance
        {
            BalanceId = 1,
            LotId = 1,
            BinId = 1,
            QuantityOnHand = 8,
            QuantityReserved = 0,
            UpdatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        return context;
    }
}
