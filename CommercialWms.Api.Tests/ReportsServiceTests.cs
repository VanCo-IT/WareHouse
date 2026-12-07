using System.Data.Common;
using CommercialWms.Api.Contracts.Reports;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using CommercialWms.Api.Controllers;
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class ReportsServiceTests
{
    [Fact]
    public async Task ReceiptReport_ExcludesDraftAndCancelledReceipts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        await using var context = await CreateReceiptContextAsync(connection);
        var service = new ReportsService(context);

        var report = await service.GetReceiptsAsync(
            new ReceiptReportQuery { Page = 1, PageSize = 25 },
            CancellationToken.None);

        Assert.Equal(2, report.Items.Count);
        Assert.Contains(report.Items, item => item.ReceiptNumber == "GR-ACCEPTED");
        Assert.Contains(report.Items, item => item.ReceiptNumber == "GR-OTHER-WAREHOUSE");
        var quantitySummary = Assert.Single(report.QuantitiesByUnit);
        Assert.Equal(12m, quantitySummary.AcceptedQuantity);
        Assert.Equal(4m, quantitySummary.RejectedQuantity);
        Assert.Equal(2, report.TotalCount);

        var controller = new ReportsController(
            service,
            new WarehouseScopeAuthorizationService(context));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("warehouse_scope", "1:Staff")],
                    "test"))
            }
        };
        var scopedResult = await controller.GetReceipts(
            new ReceiptReportQuery { Page = 1, PageSize = 25 },
            CancellationToken.None);
        var scopedReport = Assert.IsType<ReceiptReportResponse>(
            Assert.IsType<OkObjectResult>(scopedResult.Result).Value);
        var scopedReceipt = Assert.Single(scopedReport.Items);
        Assert.Equal("GR-ACCEPTED", scopedReceipt.ReceiptNumber);
        Assert.Equal(1, scopedReport.TotalCount);

        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "test"));
        var unassignedResult = await controller.GetReceipts(
            new ReceiptReportQuery { Page = 1, PageSize = 25 },
            CancellationToken.None);
        Assert.IsType<ForbidResult>(unassignedResult.Result);
    }

    private static async Task<CommercialWmsDbContext> CreateReceiptContextAsync(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;
        var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        context.Suppliers.Add(new Supplier
        {
            SupplierId = 1,
            SupplierCode = "SUP-TST",
            SupplierName = "Test Supplier",
            CountryId = 1
        });
        context.Warehouses.Add(new Warehouse
        {
            WarehouseId = 1,
            WarehouseCode = "WH-TST",
            WarehouseName = "Test Warehouse",
            Address = "Test address"
        });
        context.Warehouses.Add(new Warehouse
        {
            WarehouseId = 2,
            WarehouseCode = "WH-OTHER",
            WarehouseName = "Other Warehouse",
            Address = "Other test address"
        });
        context.ProductCategories.Add(new ProductCategory
        {
            CategoryId = 1,
            CategoryCode = "CAT-TST",
            CategoryName = "Test Category"
        });
        context.Products.Add(new Product
        {
            ProductId = 1,
            SKU = "SKU-TST",
            ProductName = "Test Product",
            CategoryId = 1
        });
        context.PurchaseOrders.Add(new PurchaseOrder
        {
            PurchaseOrderId = 1,
            PONumber = "PO-TST",
            SupplierId = 1,
            CurrencyId = 1,
            OrderDate = new DateTime(2026, 1, 1),
            ExchangeRate = 1,
            Status = "Approved"
        });
        context.PurchaseOrderDetails.Add(new PurchaseOrderDetail
        {
            PurchaseOrderDetailId = 1,
            PurchaseOrderId = 1,
            ProductId = 1,
            UnitId = 1,
            OrderedQuantity = 10,
            UnitPrice = 1
        });
        context.GoodsReceipts.AddRange(
            new GoodsReceipt
            {
                GoodsReceiptId = 1,
                ReceiptNumber = "GR-ACCEPTED",
                PurchaseOrderId = 1,
                WarehouseId = 1,
                ReceivedAt = new DateTime(2026, 1, 2),
                Status = "PartiallyAccepted"
            },
            new GoodsReceipt
            {
                GoodsReceiptId = 2,
                ReceiptNumber = "GR-DRAFT",
                PurchaseOrderId = 1,
                WarehouseId = 1,
                ReceivedAt = new DateTime(2026, 1, 2),
                Status = "Draft"
            },
            new GoodsReceipt
            {
                GoodsReceiptId = 3,
                ReceiptNumber = "GR-CANCELLED",
                PurchaseOrderId = 1,
                WarehouseId = 1,
                ReceivedAt = new DateTime(2026, 1, 2),
                Status = "Cancelled"
            },
            new GoodsReceipt
            {
                GoodsReceiptId = 4,
                ReceiptNumber = "GR-OTHER-WAREHOUSE",
                PurchaseOrderId = 1,
                WarehouseId = 2,
                ReceivedAt = new DateTime(2026, 1, 2),
                Status = "Accepted"
            });
        context.GoodsReceiptDetails.AddRange(
            CreateReceiptDetail(1, 1),
            CreateReceiptDetail(2, 2),
            CreateReceiptDetail(3, 3),
            CreateReceiptDetail(4, 4));
        await context.SaveChangesAsync();
        return context;
    }

    private static GoodsReceiptDetail CreateReceiptDetail(long detailId, long receiptId)
    {
        return new GoodsReceiptDetail
        {
            GoodsReceiptDetailId = detailId,
            GoodsReceiptId = receiptId,
            PurchaseOrderDetailId = 1,
            ProductId = 1,
            UnitId = 1,
            ReceivedQuantity = 8,
            AcceptedQuantity = 6,
            RejectedQuantity = 2
        };
    }

    private sealed class SqliteIdentityTypeInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            command.CommandText = command.CommandText
                .Replace(" bigint NOT NULL", " INTEGER NOT NULL", StringComparison.OrdinalIgnoreCase)
                .Replace(" int NOT NULL", " INTEGER NOT NULL", StringComparison.OrdinalIgnoreCase)
                .Replace(" bigint NULL", " INTEGER NULL", StringComparison.OrdinalIgnoreCase)
                .Replace(" int NULL", " INTEGER NULL", StringComparison.OrdinalIgnoreCase)
                .Replace("nvarchar(max)", "TEXT", StringComparison.OrdinalIgnoreCase)
                .Replace("varchar(max)", "TEXT", StringComparison.OrdinalIgnoreCase);
            return ValueTask.FromResult(result);
        }
    }
}
