using System.Reflection;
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
