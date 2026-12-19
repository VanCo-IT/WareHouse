using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using CommercialWms.Api.Contracts.Receiving;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class ReceivingServiceTests
{
    [Fact]
    public async Task Reinspection_AppendsAnIndependentInspectionRecord()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var service = new ReceivingService(context);

        await service.SaveQualityInspectionAsync(1, CreateInspection("Pass"), CancellationToken.None);
        var response = await service.SaveQualityInspectionAsync(
            1,
            CreateInspection("Fail"),
            CancellationToken.None);

        Assert.Equal(2, response.InspectionHistory.Count);
        Assert.Equal("Failed", response.QualityInspection?.Result);
        Assert.Equal(2, await context.QualityInspections.CountAsync());
        Assert.Equal(2, await context.QualityInspectionDetails.CountAsync());
        Assert.NotEqual(
            response.InspectionHistory[0].QualityInspectionId,
            response.InspectionHistory[1].QualityInspectionId);
    }

    [Fact]
    public async Task PartialReceipt_QualityInspectionOnlyRequiresPhysicallyReceivedLines()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 2, receivedLineCount: 1);
        var service = new ReceivingService(context);

        var response = await service.SaveQualityInspectionAsync(
            1,
            CreateInspection("Pass"),
            CancellationToken.None);

        Assert.Equal("Passed", response.QualityInspection?.Result);
        Assert.Single(response.QualityInspection!.Checks);
        Assert.Equal(2, response.Lines.Count);
        Assert.Equal(0m, response.Lines[1].ReceivedQuantity);
    }

    [Fact]
    public async Task CheckIn_RejectsNegativeQuantities()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 0);
        var service = new ReceivingService(context);
        var request = new GoodsReceiptCheckInRequest
        {
            Lines =
            [
                new GoodsReceiptCheckInLineRequest
                {
                    GoodsReceiptDetailId = 1,
                    ReceivedQuantity = -1,
                    AcceptedQuantity = 0,
                    RejectedQuantity = 0
                }
            ]
        };

        var exception = await Record.ExceptionAsync(() =>
            service.SaveCheckInAsync(1, request, null, CancellationToken.None));

        AssertReceivingError(exception, 400);
        Assert.Equal(0m, (await context.GoodsReceiptDetails.SingleAsync()).ReceivedQuantity);
    }

    [Fact]
    public async Task ReceiptSubmissionAndReturn_RequireCompleteCountsAndRecordStatusHistory()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var receiptRecord = await context.GoodsReceipts.SingleAsync();
        receiptRecord.Status = "Draft";
        receiptRecord.ReceivedByEmployeeId = 7;
        var service = new ReceivingService(context);
        var actor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "42"),
            (ClaimTypes.Name, "warehouse-manager"),
            ("employee_id", "8")));

        var submitted = await service.SubmitGoodsReceiptAsync(
            1,
            7,
            CancellationToken.None,
            AuditActor.FromClaimsPrincipal(CreatePrincipal(
                (ClaimTypes.NameIdentifier, "41"),
                (ClaimTypes.Name, "warehouse-staff"),
                ("employee_id", "7"))));
        Assert.Equal("PendingApproval", submitted.Status);
        Assert.Contains(submitted.StatusHistory, item =>
            item.ActionName == "GoodsReceiptSubmitted"
            && item.PreviousStatus == "Draft"
            && item.Status == "PendingApproval"
            && item.ActorName == "warehouse-staff");

        var returned = await service.ReturnGoodsReceiptAsync(
            1,
            "Thiếu chứng từ lô hàng",
            actor.EmployeeId,
            CancellationToken.None,
            actor);
        Assert.Equal("Returned", returned.Status);
        var history = Assert.Single(
            returned.StatusHistory,
            item => item.ActionName == "GoodsReceiptReturned");
        Assert.Equal("PendingApproval", history.PreviousStatus);
        Assert.Equal("Returned", history.Status);
        Assert.Equal("Thiếu chứng từ lô hàng", history.Reason);
        Assert.Equal("warehouse-manager", history.ActorName);
    }

    [Fact]
    public async Task ReceiptSubmission_RejectsUnclassifiedReceivedQuantity()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var receipt = await context.GoodsReceipts.SingleAsync();
        receipt.Status = "Draft";
        var line = await context.GoodsReceiptDetails.SingleAsync();
        line.AcceptedQuantity = 0;
        line.RejectedQuantity = 0;
        await context.SaveChangesAsync();

        var exception = await Record.ExceptionAsync(() =>
            new ReceivingService(context).SubmitGoodsReceiptAsync(
                1,
                7,
                CancellationToken.None));

        AssertReceivingError(exception, 409);
        Assert.Equal("Draft", (await context.GoodsReceipts.SingleAsync()).Status);
    }

    [Fact]
    public async Task ReceiptCreator_CannotApproveOwnPendingReceipt()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var receipt = await context.GoodsReceipts.SingleAsync();
        receipt.Status = "PendingApproval";
        receipt.ReceivedByEmployeeId = 7;
        await context.SaveChangesAsync();

        var exception = await Record.ExceptionAsync(() =>
            new ReceivingService(context).ConfirmGoodsReceiptAsync(
                1,
                new ConfirmGoodsReceiptRequest { Putaway = [] },
                7,
                CancellationToken.None));

        AssertReceivingError(exception, 409);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task CheckInChangedAfterQualityInspection_RequiresAnotherInspectionBeforePosting()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var service = new ReceivingService(context);
        await service.SaveQualityInspectionAsync(1, CreateInspection("Pass"), CancellationToken.None);
        await service.SaveCheckInAsync(
            1,
            new GoodsReceiptCheckInRequest
            {
                Lines =
                [
                    new GoodsReceiptCheckInLineRequest
                    {
                        GoodsReceiptDetailId = 1,
                        ReceivedQuantity = 2,
                        AcceptedQuantity = 2,
                        RejectedQuantity = 0
                    }
                ]
            },
            null,
            CancellationToken.None);

        var exception = await Record.ExceptionAsync(() => service.ConfirmGoodsReceiptAsync(
            1,
            new ConfirmGoodsReceiptRequest { Putaway = [] },
            null,
            CancellationToken.None));

        AssertReceivingError(exception, 409);
        Assert.Contains("Record a new inspection", exception!.Message);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmReceipt_PostsAcceptedPartialQuantityOnce()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var receiptRecord = await context.GoodsReceipts.SingleAsync();
        receiptRecord.Status = "Draft";
        receiptRecord.ReceivedByEmployeeId = 7;
        var line = await context.GoodsReceiptDetails.SingleAsync();
        await context.SaveChangesAsync();
        var service = new ReceivingService(context);
        var actor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "42"),
            (ClaimTypes.Name, "receiving-manager"),
            ("employee_id", "8")));
        await service.SaveCheckInAsync(
            1,
            new GoodsReceiptCheckInRequest
            {
                Lines =
                [
                    new GoodsReceiptCheckInLineRequest
                    {
                        GoodsReceiptDetailId = line.GoodsReceiptDetailId,
                        ReceivedQuantity = 10,
                        AcceptedQuantity = 6,
                        RejectedQuantity = 4
                    }
                ]
            },
            actor.EmployeeId,
            CancellationToken.None,
            actor);
        await service.SubmitGoodsReceiptAsync(
            1,
            receiptRecord.ReceivedByEmployeeId,
            CancellationToken.None,
            AuditActor.FromClaimsPrincipal(CreatePrincipal(
                (ClaimTypes.NameIdentifier, "41"),
                (ClaimTypes.Name, "warehouse-staff"),
                ("employee_id", "7"))));
        await service.SaveQualityInspectionAsync(
            1,
            CreateInspection("Pass"),
            CancellationToken.None,
            actor);
        var request = new ConfirmGoodsReceiptRequest
        {
            Putaway =
            [
                new GoodsReceiptPutawayItemRequest
                {
                    GoodsReceiptDetailId = line.GoodsReceiptDetailId,
                    Quantity = 6,
                    LotCode = "LOT-ACCEPTED",
                    ManufacturerId = 1,
                    CountryId = 1,
                    BinId = 1
                }
            ]
        };

        var receipt = await service.ConfirmGoodsReceiptAsync(
            1,
            request,
            actor.EmployeeId,
            CancellationToken.None,
            actor);

        Assert.Equal("PartiallyAccepted", receipt.Status);
        Assert.Equal(10m, receipt.Lines.Single().ReceivedQuantity);
        Assert.Equal(6m, receipt.Lines.Single().AcceptedQuantity);
        Assert.Equal(4m, receipt.Lines.Single().RejectedQuantity);
        Assert.Equal(6m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        var transaction = Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal("Receipt", transaction.TransactionType);
        Assert.Equal(6m, transaction.QuantityChange);
        Assert.Equal(8, transaction.CreatedByEmployeeId);
        Assert.NotEqual(receiptRecord.ReceivedByEmployeeId, transaction.CreatedByEmployeeId);

        foreach (var action in new[]
                 {
                     "GoodsReceiptCheckedIn",
                     "GoodsReceiptSubmitted",
                     "GoodsReceiptQualityInspected",
                     "GoodsReceiptApproved",
                     "GoodsReceiptFinalized"
                 })
        {
            var actionAudit = await context.AuditLogs.SingleAsync(item => item.ActionName == action);
            var wasSubmittedByStaff = action == "GoodsReceiptSubmitted";
            Assert.Equal(wasSubmittedByStaff ? 7 : 8, actionAudit.EmployeeId);
            Assert.Equal(wasSubmittedByStaff ? "41" : "42", GetAuditActorValue(actionAudit.NewValues, "UserId"));
            Assert.Equal(1, GetAuditValue<int>(actionAudit.NewValues, "WarehouseId"));
        }

        var retry = await Record.ExceptionAsync(() => service.ConfirmGoodsReceiptAsync(
            1,
            request,
            null,
            CancellationToken.None));

        AssertReceivingError(retry, 409);
        Assert.Single(await context.InventoryTransactions.ToListAsync());
        Assert.Equal(6m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
    }

    [Fact]
    public async Task ConfirmReceipt_ConvertsPackageQuantityToBaseUnitForInventory()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        context.Units.Add(new Unit { UnitId = 2, UnitCode = "CASE", UnitName = "Case" });
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 2,
            ProductId = 1,
            UnitId = 2,
            ConversionToBase = 100,
            IsBaseUnit = false
        });
        var orderLine = await context.PurchaseOrderDetails.SingleAsync();
        orderLine.UnitId = 2;
        var receiptLine = await context.GoodsReceiptDetails.SingleAsync();
        receiptLine.UnitId = 2;
        await context.SaveChangesAsync();

        var service = new ReceivingService(context);
        await service.SaveCheckInAsync(
            1,
            new GoodsReceiptCheckInRequest
            {
                Lines =
                [
                    new GoodsReceiptCheckInLineRequest
                    {
                        GoodsReceiptDetailId = receiptLine.GoodsReceiptDetailId,
                        ReceivedQuantity = 3,
                        AcceptedQuantity = 3,
                        RejectedQuantity = 0
                    }
                ]
            },
            null,
            CancellationToken.None);
        await service.SaveQualityInspectionAsync(1, CreateInspection("Pass"), CancellationToken.None);

        var result = await service.ConfirmGoodsReceiptAsync(
            1,
            new ConfirmGoodsReceiptRequest
            {
                Putaway =
                [
                    new GoodsReceiptPutawayItemRequest
                    {
                        GoodsReceiptDetailId = receiptLine.GoodsReceiptDetailId,
                        Quantity = 3,
                        LotCode = "LOT-CASE-100",
                        ManufacturerId = 1,
                        CountryId = 1,
                        BinId = 1
                    }
                ]
            },
            null,
            CancellationToken.None);

        Assert.Equal(3m, result.Lines.Single().AcceptedQuantity);
        Assert.Equal(300m, (await context.InventoryBalances.SingleAsync()).QuantityOnHand);
        Assert.Equal(300m, (await context.InventoryTransactions.SingleAsync()).QuantityChange);
        Assert.Equal(2, (await context.PurchaseOrderDetails.SingleAsync()).UnitId);
    }

    [Fact]
    public async Task FailedQualityCheck_PreventsAcceptedQuantityFromEnteringInventory()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 1);
        var line = await context.GoodsReceiptDetails.SingleAsync();
        line.ReceivedQuantity = 10;
        line.AcceptedQuantity = 6;
        line.RejectedQuantity = 4;
        await context.SaveChangesAsync();
        var service = new ReceivingService(context);
        await service.SaveQualityInspectionAsync(1, CreateInspection("Fail"), CancellationToken.None);

        var exception = await Record.ExceptionAsync(() => service.ConfirmGoodsReceiptAsync(
            1,
            new ConfirmGoodsReceiptRequest
            {
                Putaway =
                [
                    new GoodsReceiptPutawayItemRequest
                    {
                        GoodsReceiptDetailId = line.GoodsReceiptDetailId,
                        Quantity = 6,
                        LotCode = "LOT-REJECTED",
                        ManufacturerId = 1,
                        CountryId = 1,
                        BinId = 1
                    }
                ]
            },
            null,
            CancellationToken.None));

        AssertReceivingError(exception, 409);
        Assert.Empty(await context.InventoryBalances.ToListAsync());
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        Assert.Equal("Checking", (await context.GoodsReceipts.SingleAsync()).Status);
    }

    [Fact]
    public async Task PurchaseOrderCreationAndSubmission_AreRecordedInAuditHistory()
    {
        await using var context = await CreateContextAsync(receiptLineCount: 1, receivedLineCount: 0);
        context.Employees.Add(new Employee
        {
            EmployeeId = 7,
            EmployeeCode = "EMP-AUDIT-7",
            FullName = "Linked Audit Employee"
        });
        await context.SaveChangesAsync();

        var service = new ReceivingService(context);
        var linkedActor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "42"),
            (ClaimTypes.Name, "linked-user"),
            ("employee_id", "7")));
        var unlinkedAdminActor = AuditActor.FromClaimsPrincipal(CreatePrincipal(
            (ClaimTypes.NameIdentifier, "1"),
            (ClaimTypes.Name, "admin-without-employee")));
        var created = await service.CreatePurchaseOrderAsync(
            new CreatePurchaseOrderRequest
            {
                SupplierId = 1,
                CurrencyId = 1,
                ExchangeRate = 1,
                OrderDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                CreatedByEmployeeId = linkedActor.EmployeeId,
                Lines =
                [
                    new CreatePurchaseOrderLineRequest
                    {
                        ProductId = 1,
                        UnitId = 1,
                        OrderedQuantity = 5,
                        UnitPrice = 2
                    }
                ]
            },
            CancellationToken.None,
            linkedActor);

        var submitted = await service.SubmitPurchaseOrderAsync(
            created.PurchaseOrderId,
            null,
            CancellationToken.None,
            unlinkedAdminActor);

        Assert.Equal("Submitted", submitted.Status);
        var createdAudit = await context.AuditLogs.SingleAsync(item => item.ActionName == "PurchaseOrderCreated");
        Assert.Equal(7, createdAudit.EmployeeId);
        Assert.Equal("42", GetAuditActorValue(createdAudit.NewValues, "UserId"));
        Assert.Equal("linked-user", GetAuditActorValue(createdAudit.NewValues, "UserName"));

        var submittedAudit = await context.AuditLogs.SingleAsync(item => item.ActionName == "PurchaseOrderSubmitted");
        Assert.Null(submittedAudit.EmployeeId);
        Assert.Equal("1", GetAuditActorValue(submittedAudit.NewValues, "UserId"));
        Assert.Equal("admin-without-employee", GetAuditActorValue(submittedAudit.NewValues, "UserName"));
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

    private static SaveQualityInspectionRequest CreateInspection(string result)
    {
        return new SaveQualityInspectionRequest
        {
            Checks =
            [
                new SaveQualityInspectionCheckRequest
                {
                    GoodsReceiptDetailId = 1,
                    CheckName = "Packaging",
                    Result = result,
                    Note = null
                }
            ]
        };
    }

    private static void AssertReceivingError(Exception? exception, int expectedStatusCode)
    {
        Assert.NotNull(exception);
        Assert.Equal("ReceivingOperationException", exception.GetType().Name);
        var statusCode = exception.GetType()
            .GetProperty("StatusCode", BindingFlags.Public | BindingFlags.Instance)
            ?.GetValue(exception);
        Assert.Equal(expectedStatusCode, statusCode);
    }

    private static async Task<CommercialWmsDbContext> CreateContextAsync(
        int receiptLineCount,
        int receivedLineCount)
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"ReceivingTests-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var context = new CommercialWmsDbContext(options);
        context.Suppliers.Add(new Supplier
        {
            SupplierId = 1,
            SupplierCode = "SUP-TEST",
            SupplierName = "Test Supplier",
            CountryId = 1
        });
        context.Currencies.Add(new Currency
        {
            CurrencyId = 1,
            CurrencyCode = "TST",
            CurrencyName = "Test Currency"
        });
        context.Warehouses.Add(new Warehouse
        {
            WarehouseId = 1,
            WarehouseCode = "WH-TEST",
            WarehouseName = "Test Warehouse",
            Address = "Test address"
        });
        context.ProductCategories.Add(new ProductCategory
        {
            CategoryId = 1,
            CategoryCode = "CAT-TEST",
            CategoryName = "Test Category"
        });
        context.Units.Add(new Unit { UnitId = 1, UnitCode = "EA", UnitName = "Each" });
        context.Countries.Add(new Country
        {
            CountryId = 1,
            CountryCode = "TST",
            CountryName = "Test Country"
        });
        context.Manufacturers.Add(new Manufacturer
        {
            ManufacturerId = 1,
            ManufacturerCode = "MFR-TEST",
            ManufacturerName = "Test Manufacturer",
            CountryId = 1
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
        context.PurchaseOrders.Add(new PurchaseOrder
        {
            PurchaseOrderId = 1,
            PONumber = "PO-TEST",
            SupplierId = 1,
            CurrencyId = 1,
            OrderDate = new DateTime(2026, 1, 1),
            ExchangeRate = 1,
            Status = "Approved"
        });
        context.GoodsReceipts.Add(new GoodsReceipt
        {
            GoodsReceiptId = 1,
            ReceiptNumber = "GR-TEST",
            PurchaseOrderId = 1,
            WarehouseId = 1,
            ReceivedAt = new DateTime(2026, 1, 2),
            Status = "Checking"
        });
        for (var index = 1; index <= receiptLineCount; index++)
        {
            context.Products.Add(new Product
            {
                ProductId = index,
                SKU = $"SKU-{index}",
                ProductName = $"Product {index}",
                CategoryId = 1
            });
            context.ProductUnits.Add(new ProductUnit
            {
                ProductUnitId = index,
                ProductId = index,
                UnitId = 1,
                ConversionToBase = 1,
                IsBaseUnit = true
            });
            context.SupplierProducts.Add(new SupplierProduct
            {
                SupplierProductId = index,
                SupplierId = 1,
                ProductId = index,
                ManufacturerId = 1,
                IsActive = true
            });
            context.PurchaseOrderDetails.Add(new PurchaseOrderDetail
            {
                PurchaseOrderDetailId = index,
                PurchaseOrderId = 1,
                ProductId = index,
                UnitId = 1,
                OrderedQuantity = 10,
                UnitPrice = 1
            });
            context.GoodsReceiptDetails.Add(new GoodsReceiptDetail
            {
                GoodsReceiptDetailId = index,
                GoodsReceiptId = 1,
                PurchaseOrderDetailId = index,
                ProductId = index,
                UnitId = 1,
                ReceivedQuantity = index <= receivedLineCount ? 1 : 0,
                AcceptedQuantity = index <= receivedLineCount ? 1 : 0,
                RejectedQuantity = 0
            });
        }

        await context.SaveChangesAsync();
        return context;
    }
}
