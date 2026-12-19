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
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class ReportsServiceTests
{
    [Fact]
    public async Task ReportsController_HidesUnexpectedExceptionDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;
        await using var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        var controller = new ReportsController(
            new ThrowingReportsService(),
            new WarehouseScopeAuthorizationService(context),
            NullLogger<ReportsController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("warehouse_scope", "1:Manager")],
                    "test"))
            }
        };
        controller.HttpContext.Request.Path = "/api/reports/overview";

        var result = await controller.GetOverview(
            new ReportRangeQuery(),
            CancellationToken.None);

        var problem = Assert.IsType<ProblemDetails>(
            Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Equal(StatusCodes.Status500InternalServerError, problem.Status);
        Assert.Equal("Report query failed", problem.Title);
        Assert.DoesNotContain("TRANSLATION_SECRET", problem.Detail);
        Assert.Equal("/api/reports/overview", problem.Instance);
    }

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
            new WarehouseScopeAuthorizationService(context),
            NullLogger<ReportsController>.Instance);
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

    [Fact]
    public async Task Overview_AggregatesTransactionTypesAndStockWithoutMaterializingRawRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        await using var context = await CreateReceiptContextAsync(connection);

        context.Countries.Add(new Country
        {
            CountryId = 2,
            CountryCode = "JP",
            CountryName = "Japan"
        });
        context.Manufacturers.Add(new Manufacturer
        {
            ManufacturerId = 1,
            ManufacturerCode = "MFR-TST",
            ManufacturerName = "Test Manufacturer",
            CountryId = 2
        });
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 2,
            ProductId = 1,
            UnitId = 1,
            ConversionToBase = 1,
            IsBaseUnit = true
        });
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = 1,
            WarehouseId = 1,
            ZoneCode = "Z1",
            ZoneName = "Zone 1"
        });
        context.WarehouseAisles.Add(new WarehouseAisle
        {
            AisleId = 1,
            ZoneId = 1,
            AisleCode = "A1"
        });
        context.WarehouseRacks.Add(new WarehouseRack
        {
            RackId = 1,
            AisleId = 1,
            RackCode = "R1"
        });
        context.WarehouseShelves.Add(new WarehouseShelf
        {
            ShelfId = 1,
            RackId = 1,
            ShelfCode = "S1"
        });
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
            LotCode = "LOT-TST",
            ProductId = 1,
            ManufacturerId = 1,
            CountryId = 2,
            CreatedAt = new DateTime(2026, 1, 1)
        });
        context.InventoryBalances.Add(new InventoryBalance
        {
            BalanceId = 1,
            LotId = 1,
            BinId = 1,
            QuantityOnHand = 10,
            QuantityReserved = 3,
            UpdatedAt = new DateTime(2026, 1, 2)
        });
        context.InventoryTransactions.Add(new InventoryTransaction
        {
            TransactionId = 1,
            LotId = 1,
            WarehouseId = 1,
            BinId = 1,
            TransactionType = "Receipt",
            QuantityChange = 10,
            OccurredAt = new DateTime(2026, 1, 2)
        });
        await context.SaveChangesAsync();

        var report = await new ReportsService(context).GetOverviewAsync(
            new ReportRangeQuery(),
            CancellationToken.None);

        Assert.Equal(2, report.PostedReceiptCount);
        Assert.Equal(0, report.ShippedDeliveryCount);
        Assert.Equal(1, report.InventoryBalanceCount);
        var transaction = Assert.Single(report.Transactions);
        Assert.Equal("Receipt", transaction.TransactionType);
        Assert.Equal(1, transaction.Count);
        var stock = Assert.Single(report.StockByProduct);
        Assert.Equal(10m, stock.QuantityOnHand);
        Assert.Equal(3m, stock.QuantityReserved);
        Assert.Equal(7m, stock.QuantityAvailable);
        Assert.Equal("EA", stock.BaseUnitCode);
    }

    [Fact]
    public async Task ShipmentReport_TranslatesSummaryAndPaginationAndExcludesUnshippedStatuses()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        await using var context = await CreateReportContextAsync(connection);

        var report = await new ReportsService(context).GetShipmentsAsync(
            new ShipmentReportQuery
            {
                FromDate = new DateOnly(2026, 1, 2),
                ToDate = new DateOnly(2026, 1, 2),
                WarehouseId = 1,
                ProductId = 1,
                Page = 1,
                PageSize = 25
            },
            CancellationToken.None,
            [1]);

        var shipment = Assert.Single(report.Items);
        Assert.Equal("DL-SHIPPED", shipment.DeliveryNumber);
        Assert.Equal(4m, shipment.ShippedQuantity);
        Assert.Equal(1, report.TotalCount);
        var quantity = Assert.Single(report.QuantitiesByUnit);
        Assert.Equal("EA", quantity.UnitCode);
        Assert.Equal(4m, quantity.ShippedQuantity);
    }

    [Fact]
    public async Task StockAlerts_TranslatesCombinedBranchesAndAppliesWarehouseAndProductFilters()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        await using var context = await CreateReportContextAsync(connection);

        var report = await new ReportsService(context).GetStockAlertsAsync(
            new StockAlertQuery
            {
                WarehouseId = 1,
                ProductId = 1,
                QuantityBasis = "Available",
                Page = 1,
                PageSize = 25
            },
            CancellationToken.None,
            [1]);

        Assert.Equal(2, report.TotalCount);
        Assert.Collection(
            report.Items.OrderBy(item => item.AlertType),
            item =>
            {
                Assert.Equal("BelowMinimum", item.AlertType);
                Assert.Equal("Available", item.QuantityBasis);
                Assert.Equal(3m, item.Quantity);
                Assert.Equal(5m, item.Threshold);
            },
            item =>
            {
                Assert.Equal("BelowSafety", item.AlertType);
                Assert.Equal(6m, item.Threshold);
            });
    }

    [Fact]
    public async Task StockCountReport_TranslatesFiltersAndPaginationAndExcludesDraftCounts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        await using var context = await CreateReportContextAsync(connection);

        var report = await new ReportsService(context).GetStockCountsAsync(
            new StockCountReportQuery
            {
                FromDate = new DateOnly(2026, 1, 2),
                ToDate = new DateOnly(2026, 1, 2),
                WarehouseId = 1,
                ProductId = 1,
                Page = 1,
                PageSize = 25
            },
            CancellationToken.None,
            [1]);

        var count = Assert.Single(report.Items);
        Assert.Equal("SC-COMPLETED", count.StockCountNumber);
        Assert.Equal(5m, count.SystemQuantity);
        Assert.Equal(8m, count.ActualQuantity);
        Assert.Equal(3m, count.DifferenceQuantity);
        Assert.Equal(1, report.TotalCount);
    }

    [Fact]
    public async Task ExpirySlowMovingAndInventoryReports_ExecuteWithWarehouseAndProductFilters()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        await using var context = await CreateReportContextAsync(connection);
        var cancellationToken = CancellationToken.None;
        var reportsService = new ReportsService(context);
        var inventoryService = new InventoryService(context);

        var expiry = await reportsService.GetExpiryAlertsAsync(
            new ExpiryAlertQuery
            {
                AsOfDate = new DateOnly(2026, 1, 2),
                ExpiryWithinDays = 10,
                WarehouseId = 1,
                ProductId = 1
            },
            cancellationToken,
            [1]);
        var expiryItem = Assert.Single(expiry.Items);
        Assert.Equal("ExpiringSoon", expiryItem.AlertType);

        var slowMoving = await reportsService.GetSlowMovingAsync(
            new SlowMovingQuery
            {
                AsOfDate = new DateOnly(2026, 1, 2),
                InactiveDays = 10,
                WarehouseId = 1,
                ProductId = 1
            },
            cancellationToken,
            [1]);
        var slowMovingItem = Assert.Single(slowMoving.Items);
        Assert.Equal("LOT-REPORT", slowMovingItem.LotCode);

        var stock = await inventoryService.GetStockAsync(
            null,
            1,
            1,
            null,
            false,
            1,
            25,
            cancellationToken,
            [1]);
        var stockItem = Assert.Single(stock.Items);
        Assert.Equal(4m, stockItem.QuantityOnHand);

        var transactions = await inventoryService.GetTransactionsAsync(
            1,
            1,
            null,
            new DateOnly(2025, 12, 1),
            new DateOnly(2025, 12, 1),
            1,
            25,
            cancellationToken,
            [1]);
        var transaction = Assert.Single(transactions.Items);
        Assert.Equal("Receipt", transaction.TransactionType);
    }

    private static async Task<CommercialWmsDbContext> CreateReportContextAsync(SqliteConnection connection)
    {
        var context = await CreateReceiptContextAsync(connection);
        context.Manufacturers.Add(new Manufacturer
        {
            ManufacturerId = 1,
            ManufacturerCode = "MFR-REPORT",
            ManufacturerName = "Report Manufacturer",
            CountryId = 1
        });
        context.Customers.Add(new Customer
        {
            CustomerId = 1,
            CustomerCode = "CUS-REPORT",
            CustomerName = "Report Customer",
            CustomerTypeId = 1
        });
        context.SalesOrders.Add(new SalesOrder
        {
            SalesOrderId = 1,
            SalesOrderNumber = "SO-REPORT",
            CustomerId = 1,
            OrderDate = new DateTime(2026, 1, 1),
            CurrencyId = 1,
            ExchangeRate = 1,
            Status = "Approved"
        });
        context.SalesOrderDetails.Add(new SalesOrderDetail
        {
            SalesOrderDetailId = 1,
            SalesOrderId = 1,
            ProductId = 1,
            Quantity = 10,
            UnitId = 1,
            UnitPrice = 1
        });
        context.Deliveries.AddRange(
            new Delivery
            {
                DeliveryId = 1,
                DeliveryNumber = "DL-SHIPPED",
                SalesOrderId = 1,
                WarehouseId = 1,
                ShippedAt = new DateTime(2026, 1, 2),
                Status = "Shipped"
            },
            new Delivery
            {
                DeliveryId = 2,
                DeliveryNumber = "DL-DRAFT",
                SalesOrderId = 1,
                WarehouseId = 1,
                ShippedAt = new DateTime(2026, 1, 2),
                Status = "Draft"
            },
            new Delivery
            {
                DeliveryId = 3,
                DeliveryNumber = "DL-CANCELLED",
                SalesOrderId = 1,
                WarehouseId = 1,
                ShippedAt = new DateTime(2026, 1, 2),
                Status = "Cancelled"
            });
        context.DeliveryDetails.AddRange(
            new DeliveryDetail
            {
                DeliveryDetailId = 1,
                DeliveryId = 1,
                SalesOrderDetailId = 1,
                LotId = 1,
                Quantity = 4
            },
            new DeliveryDetail
            {
                DeliveryDetailId = 2,
                DeliveryId = 2,
                SalesOrderDetailId = 1,
                LotId = 1,
                Quantity = 7
            },
            new DeliveryDetail
            {
                DeliveryDetailId = 3,
                DeliveryId = 3,
                SalesOrderDetailId = 1,
                LotId = 1,
                Quantity = 9
            });
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = 1,
            WarehouseId = 1,
            ZoneCode = "Z-REPORT",
            ZoneName = "Report Zone"
        });
        context.WarehouseAisles.Add(new WarehouseAisle
        {
            AisleId = 1,
            ZoneId = 1,
            AisleCode = "A-REPORT"
        });
        context.WarehouseRacks.Add(new WarehouseRack
        {
            RackId = 1,
            AisleId = 1,
            RackCode = "R-REPORT"
        });
        context.WarehouseShelves.Add(new WarehouseShelf
        {
            ShelfId = 1,
            RackId = 1,
            ShelfCode = "S-REPORT"
        });
        context.WarehouseBins.Add(new WarehouseBin
        {
            BinId = 1,
            ShelfId = 1,
            BinCode = "B-REPORT",
            IsActive = true
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 1,
            LotCode = "LOT-REPORT",
            ProductId = 1,
            ManufacturerId = 1,
            CountryId = 1,
            ExpiryDate = new DateOnly(2026, 1, 5),
            CreatedAt = new DateTime(2026, 1, 1)
        });
        context.InventoryBalances.Add(new InventoryBalance
        {
            BalanceId = 1,
            LotId = 1,
            BinId = 1,
            QuantityOnHand = 4,
            QuantityReserved = 1,
            UpdatedAt = new DateTime(2026, 1, 2)
        });
        context.InventoryTransactions.Add(new InventoryTransaction
        {
            TransactionId = 1,
            LotId = 1,
            WarehouseId = 1,
            BinId = 1,
            TransactionType = "Receipt",
            QuantityChange = 4,
            OccurredAt = new DateTime(2025, 12, 1)
        });
        context.ProductWarehousePolicies.Add(new ProductWarehousePolicy
        {
            PolicyId = 1,
            ProductId = 1,
            WarehouseId = 1,
            MinQuantity = 5,
            MaxQuantity = 7,
            SafetyQuantity = 6
        });
        context.StockCounts.AddRange(
            new StockCount
            {
                StockCountId = 1,
                StockCountNumber = "SC-COMPLETED",
                WarehouseId = 1,
                CountDate = new DateTime(2026, 1, 2),
                Status = "Completed"
            },
            new StockCount
            {
                StockCountId = 2,
                StockCountNumber = "SC-DRAFT",
                WarehouseId = 1,
                CountDate = new DateTime(2026, 1, 2),
                Status = "Draft"
            });
        context.StockCountDetails.AddRange(
            new StockCountDetail
            {
                StockCountDetailId = 1,
                StockCountId = 1,
                LotId = 1,
                BinId = 1,
                SystemQuantity = 5,
                ActualQuantity = 8
            },
            new StockCountDetail
            {
                StockCountDetailId = 2,
                StockCountId = 2,
                LotId = 1,
                BinId = 1,
                SystemQuantity = 5,
                ActualQuantity = 10
            });
        await context.SaveChangesAsync();
        return context;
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

    private sealed class ThrowingReportsService : IReportsService
    {
        public Task<ReportOverviewResponse> GetOverviewAsync(
            ReportRangeQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            Task.FromException<ReportOverviewResponse>(
                new InvalidOperationException("TRANSLATION_SECRET"));

        public Task<ReceiptReportResponse> GetReceiptsAsync(
            ReceiptReportQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            throw new NotImplementedException();

        public Task<ShipmentReportResponse> GetShipmentsAsync(
            ShipmentReportQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            throw new NotImplementedException();

        public Task<ReportPage<StockAlertRow>> GetStockAlertsAsync(
            StockAlertQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            throw new NotImplementedException();

        public Task<ReportPage<ExpiryAlertRow>> GetExpiryAlertsAsync(
            ExpiryAlertQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            throw new NotImplementedException();

        public Task<ReportPage<SlowMovingRow>> GetSlowMovingAsync(
            SlowMovingQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            throw new NotImplementedException();

        public Task<ReportPage<StockCountReportRow>> GetStockCountsAsync(
            StockCountReportQuery query,
            CancellationToken cancellationToken,
            int[]? warehouseScope = null) =>
            throw new NotImplementedException();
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
