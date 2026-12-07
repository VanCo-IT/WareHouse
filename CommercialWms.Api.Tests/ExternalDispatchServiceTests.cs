using System.Reflection;
using CommercialWms.Api.Contracts.ExternalDispatch;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class ExternalDispatchServiceTests
{
    [Fact]
    public async Task DispatchRequiresApprovalAndPassingQc_ThenIssuesOnlyOnShip()
    {
        await using var context = await CreateContextAsync();
        var service = new ExternalDispatchService(context);
        var dispatch = await CreateDispatchAsync(service);

        await AssertDispatchErrorAsync(
            () => service.StartPickingAsync(dispatch.ExternalDispatchId, null, CancellationToken.None),
            409);

        await service.ApproveDispatchAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        var picking = await service.StartPickingAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        Assert.Equal("Picking", picking.Status);
        Assert.Equal(4m, (await context.InventoryBalances.SingleAsync()).QuantityReserved);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());

        await SaveInspectionAsync(service, context, dispatch.ExternalDispatchId, "Pass");
        await AssertDispatchErrorAsync(
            () => service.ShipDispatchAsync(
                dispatch.ExternalDispatchId,
                ShipmentFor(dispatch, 3),
                null,
                CancellationToken.None),
            400);
        var shipped = await service.ShipDispatchAsync(
            dispatch.ExternalDispatchId,
            ShipmentFor(dispatch, 2),
            null,
            CancellationToken.None);

        Assert.Equal("Shipped", shipped.Status);
        var balance = await context.InventoryBalances.SingleAsync();
        Assert.Equal(4m, balance.QuantityOnHand);
        Assert.Equal(0m, balance.QuantityReserved);
        var ledger = Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal("Issue", ledger.TransactionType);
        Assert.Equal(-4m, ledger.QuantityChange);
        Assert.Equal("ExternalDispatchDetail", ledger.ReferenceType);
        Assert.Equal(shipped.Lines[0].ExternalDispatchDetailId, ledger.ReferenceId);
        await AssertDispatchErrorAsync(
            () => service.ShipDispatchAsync(
                dispatch.ExternalDispatchId,
                ShipmentFor(dispatch, 2),
                null,
                CancellationToken.None),
            409);

        var delivered = await service.MarkDeliveredAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        Assert.Equal("Delivered", delivered.Status);
        Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal(4m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
    }

    [Fact]
    public async Task FailedLatestInspectionBlocksShipment_AndCancellationReleasesReservation()
    {
        await using var context = await CreateContextAsync();
        var service = new ExternalDispatchService(context);
        var dispatch = await CreateDispatchAsync(service);
        await service.ApproveDispatchAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        await service.StartPickingAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        await SaveInspectionAsync(service, context, dispatch.ExternalDispatchId, "Fail");

        await AssertDispatchErrorAsync(
            () => service.ShipDispatchAsync(
                dispatch.ExternalDispatchId,
                ShipmentFor(dispatch, 2),
                null,
                CancellationToken.None),
            409);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        Assert.Equal(0m, (await context.ExternalDispatchDetails.SingleAsync()).QcPassedQuantity);
        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);

        await service.CancelDispatchAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        var balance = await context.InventoryBalances.SingleAsync();
        Assert.Equal(8m, balance.QuantityOnHand);
        Assert.Equal(0m, balance.QuantityReserved);
        Assert.Equal("Cancelled", (await context.ExternalDispatches.SingleAsync()).Status);
    }

    [Fact]
    public async Task PassingLinesCanShipPartialActualQuantity_WhileFailedLinesAreHeld()
    {
        await using var context = await CreateContextAsync();
        var service = new ExternalDispatchService(context);
        var dispatch = await service.CreateDispatchAsync(
            new CreateExternalDispatchRequest(
                1,
                "External recipient",
                "Test address",
                "Partial shipment",
                [
                    new CreateExternalDispatchLineRequest(1, 1, 1, 1, 2),
                    new CreateExternalDispatchLineRequest(1, 1, 1, 1, 1)
                ]),
            null,
            CancellationToken.None);
        await service.ApproveDispatchAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        await service.StartPickingAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        await SaveInspectionResultsAsync(
            service,
            context,
            dispatch.ExternalDispatchId,
            ["Fail", "Pass"]);
        var details = await context.ExternalDispatchDetails
            .Where(item => item.ExternalDispatchId == dispatch.ExternalDispatchId)
            .OrderBy(item => item.ExternalDispatchDetailId)
            .ToArrayAsync();

        var shipped = await service.ShipDispatchAsync(
            dispatch.ExternalDispatchId,
            new ShipExternalDispatchRequest([
                new ShipExternalDispatchLineRequest(details[0].ExternalDispatchDetailId, 0),
                new ShipExternalDispatchLineRequest(details[1].ExternalDispatchDetailId, 0.5m)
            ]),
            null,
            CancellationToken.None);

        Assert.Equal(0m, shipped.Lines.Single(item =>
            item.ExternalDispatchDetailId == details[0].ExternalDispatchDetailId).ActualShippedQuantity);
        Assert.Equal(0.5m, shipped.Lines.Single(item =>
            item.ExternalDispatchDetailId == details[1].ExternalDispatchDetailId).ActualShippedQuantity);
        var balance = await context.InventoryBalances.SingleAsync();
        Assert.Equal(7m, balance.QuantityOnHand);
        Assert.Equal(0m, balance.QuantityReserved);
        var ledger = Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal(-1m, ledger.QuantityChange);
        Assert.Equal(details[1].ExternalDispatchDetailId, ledger.ReferenceId);
        Assert.Equal(0m, (await context.ExternalDispatchDetails
            .SingleAsync(item => item.ExternalDispatchDetailId == details[0].ExternalDispatchDetailId))
            .QcPassedQuantity);
    }

    [Fact]
    public async Task ActualShipmentCannotExceedQcPassedQuantity()
    {
        await using var context = await CreateContextAsync();
        var service = new ExternalDispatchService(context);
        var dispatch = await CreateDispatchAsync(service);
        await service.ApproveDispatchAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        await service.StartPickingAsync(dispatch.ExternalDispatchId, null, CancellationToken.None);
        var line = Assert.Single(await context.ExternalDispatchDetails.ToListAsync());
        await service.SaveQualityInspectionAsync(
            dispatch.ExternalDispatchId,
            new SaveExternalDispatchQualityInspectionRequest(
                null,
                null,
                [new SaveExternalDispatchQualityCheckRequest(
                    line.ExternalDispatchDetailId,
                    "Visual inspection",
                    "Pass",
                    1,
                    null)]),
            CancellationToken.None);
        var current = await service.GetDispatchAsync(dispatch.ExternalDispatchId, CancellationToken.None);

        await AssertDispatchErrorAsync(
            () => service.ShipDispatchAsync(
                dispatch.ExternalDispatchId,
                ShipmentFor(current, 1.5m),
                null,
                CancellationToken.None),
            409);

        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        var shipped = await service.ShipDispatchAsync(
            dispatch.ExternalDispatchId,
            ShipmentFor(current, 1),
            null,
            CancellationToken.None);
        Assert.Equal(1m, Assert.Single(shipped.Lines).QcPassedQuantity);
        Assert.Equal(1m, Assert.Single(shipped.Lines).ActualShippedQuantity);
        Assert.Equal(-2m, (await context.InventoryTransactions.SingleAsync()).QuantityChange);
    }

    [Fact]
    public async Task LegacyDispatchWithUnknownQcQuantityCannotBeShipped()
    {
        await using var context = await CreateContextAsync();
        var service = new ExternalDispatchService(context);
        var dispatch = await CreateDispatchAsync(service);
        var detail = await context.ExternalDispatchDetails.SingleAsync();
        detail.QcPassedQuantity = null;
        var entity = await context.ExternalDispatches.SingleAsync();
        entity.Status = "Picking";
        var inspection = new ExternalDispatchQualityInspection
        {
            InspectionNumber = "LEGACY-QC-1",
            ExternalDispatchId = entity.ExternalDispatchId,
            InspectedAt = DateTime.UtcNow,
            Result = "Passed"
        };
        context.ExternalDispatchQualityInspections.Add(inspection);
        await context.SaveChangesAsync();
        context.ExternalDispatchQualityInspectionDetails.Add(new ExternalDispatchQualityInspectionDetail
        {
            ExternalDispatchQualityInspectionId = inspection.ExternalDispatchQualityInspectionId,
            ExternalDispatchDetailId = detail.ExternalDispatchDetailId,
            CheckName = "Legacy inspection",
            Result = "Pass",
            QcPassedQuantity = null
        });
        await context.SaveChangesAsync();
        var current = await service.GetDispatchAsync(entity.ExternalDispatchId, CancellationToken.None);

        await AssertDispatchErrorAsync(
            () => service.ShipDispatchAsync(
                entity.ExternalDispatchId,
                ShipmentFor(current, 1),
                null,
                CancellationToken.None),
            409);

        Assert.Equal(8m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task InvalidLotProductPairIsRejectedBeforeDispatchIsCreated()
    {
        await using var context = await CreateContextAsync();
        var service = new ExternalDispatchService(context);
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 2,
            LotCode = "LOT-OTHER",
            ProductId = 2,
            ManufacturerId = 1,
            CountryId = 1
        });
        await context.SaveChangesAsync();

        await AssertDispatchErrorAsync(
            () => service.CreateDispatchAsync(
                new CreateExternalDispatchRequest(
                    1,
                    "Recipient",
                    "Address",
                    "External delivery",
                    [new CreateExternalDispatchLineRequest(1, 1, 2, 1, 2)]),
                null,
                CancellationToken.None),
            422);

        Assert.Empty(await context.ExternalDispatches.ToListAsync());
        Assert.Empty(await context.ExternalDispatchDetails.ToListAsync());
    }

    [Fact]
    public void ExternalDispatchIssuePostingIndex_IsUniqueAndFiltered()
    {
        using var context = new CommercialWmsDbContext(
            new DbContextOptionsBuilder<CommercialWmsDbContext>()
                .UseInMemoryDatabase($"ExternalDispatchModelTests-{Guid.NewGuid():N}")
                .Options);

        var index = context.Model.FindEntityType(typeof(InventoryTransaction))!
            .GetIndexes()
            .Single(item => item.GetDatabaseName() == "UX_InventoryTransactions_ExternalDispatchIssue");

        Assert.True(index.IsUnique);
        Assert.Equal(
            "[ReferenceType] = 'ExternalDispatchDetail' AND [TransactionType] = 'Issue'",
            index.GetFilter());
    }

    private static async Task<ExternalDispatchResponse> CreateDispatchAsync(ExternalDispatchService service) =>
        await service.CreateDispatchAsync(
            new CreateExternalDispatchRequest(
                1,
                "External recipient",
                "Test address",
                "Customer delivery",
                [new CreateExternalDispatchLineRequest(1, 1, 1, 1, 2)]),
            null,
            CancellationToken.None);

    private static async Task SaveInspectionAsync(
        ExternalDispatchService service,
        CommercialWmsDbContext context,
        long dispatchId,
        string result) =>
        await SaveInspectionResultsAsync(service, context, dispatchId, [result]);

    private static async Task SaveInspectionResultsAsync(
        ExternalDispatchService service,
        CommercialWmsDbContext context,
        long dispatchId,
        IReadOnlyList<string> results)
    {
        var details = await context.ExternalDispatchDetails
            .Where(item => item.ExternalDispatchId == dispatchId)
            .OrderBy(item => item.ExternalDispatchDetailId)
            .ToListAsync();
        await service.SaveQualityInspectionAsync(
            dispatchId,
            new SaveExternalDispatchQualityInspectionRequest(
                null,
                null,
                details.Select(item => new SaveExternalDispatchQualityCheckRequest(
                    item.ExternalDispatchDetailId,
                    "Visual inspection",
                    results[details.IndexOf(item)],
                    results[details.IndexOf(item)] == "Pass" ? item.PlannedQuantity : 0,
                    null)).ToArray()),
            CancellationToken.None);
    }

    private static ShipExternalDispatchRequest ShipmentFor(
        ExternalDispatchResponse dispatch,
        decimal quantity) =>
        new(dispatch.Lines.Select(item => new ShipExternalDispatchLineRequest(
            item.ExternalDispatchDetailId,
            quantity)).ToArray());

    private static async Task AssertDispatchErrorAsync(Func<Task> action, int expectedStatusCode)
    {
        var exception = await Record.ExceptionAsync(action);
        Assert.NotNull(exception);
        Assert.Equal("ExternalDispatchOperationException", exception.GetType().Name);
        var statusCode = exception.GetType()
            .GetProperty("StatusCode", BindingFlags.Public | BindingFlags.Instance)
            ?.GetValue(exception);
        Assert.Equal(expectedStatusCode, statusCode);
    }

    private static async Task<CommercialWmsDbContext> CreateContextAsync()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"ExternalDispatchTests-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var context = new CommercialWmsDbContext(options);
        context.Units.Add(new Unit { UnitId = 1, UnitCode = "EA", UnitName = "Each" });
        context.Products.AddRange(
            new Product { ProductId = 1, SKU = "EXT-1", ProductName = "Item 1", CategoryId = 1 },
            new Product { ProductId = 2, SKU = "EXT-2", ProductName = "Item 2", CategoryId = 1 });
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
            WarehouseCode = "WH-EXT",
            WarehouseName = "External dispatch test warehouse",
            Address = "Test address"
        });
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = 1,
            WarehouseId = 1,
            ZoneCode = "Z1",
            ZoneName = "Zone 1"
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
            LotCode = "LOT-EXT-1",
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
