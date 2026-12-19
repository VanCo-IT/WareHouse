using CommercialWms.Api.Contracts.Reports;
using CommercialWms.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class ReportQueryException(string message) : Exception(message);

public sealed class ReportsService(CommercialWmsDbContext dbContext) : IReportsService
{
    private const int MaximumPageSize = 100;
    private static readonly string[] PostedReceiptStatuses = ["Accepted", "PartiallyAccepted"];
    private static readonly string[] ShippedDeliveryStatuses = ["Shipped", "Delivered"];
    private static readonly string[] CompletedStockCountStatuses = ["Completed"];

    public async Task<ReportOverviewResponse> GetOverviewAsync(
        ReportRangeQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidateRange(query.FromDate, query.ToDate);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        var (start, endExclusive) = GetDateRange(query.FromDate, query.ToDate);

        var receipts = dbContext.GoodsReceipts.AsNoTracking()
            .Where(item => PostedReceiptStatuses.Contains(item.Status));
        if (warehouseScope is not null) receipts = receipts.Where(item => warehouseScope.Contains(item.WarehouseId));
        if (start.HasValue) receipts = receipts.Where(item => item.ReceivedAt >= start.Value);
        if (endExclusive.HasValue) receipts = receipts.Where(item => item.ReceivedAt < endExclusive.Value);
        if (query.WarehouseId.HasValue)
        {
            receipts = receipts.Where(item => item.WarehouseId == query.WarehouseId.Value);
        }
        if (query.ProductId.HasValue)
        {
            receipts = receipts.Where(item => dbContext.GoodsReceiptDetails.Any(
                detail => detail.GoodsReceiptId == item.GoodsReceiptId
                    && detail.ProductId == query.ProductId.Value));
        }

        var deliveries = dbContext.Deliveries.AsNoTracking()
            .Where(item => ShippedDeliveryStatuses.Contains(item.Status) && item.ShippedAt.HasValue);
        if (warehouseScope is not null) deliveries = deliveries.Where(item => warehouseScope.Contains(item.WarehouseId));
        if (start.HasValue) deliveries = deliveries.Where(item => item.ShippedAt >= start.Value);
        if (endExclusive.HasValue) deliveries = deliveries.Where(item => item.ShippedAt < endExclusive.Value);
        if (query.WarehouseId.HasValue)
        {
            deliveries = deliveries.Where(item => item.WarehouseId == query.WarehouseId.Value);
        }
        if (query.ProductId.HasValue)
        {
            deliveries = deliveries.Where(item => dbContext.DeliveryDetails
                .Join(dbContext.SalesOrderDetails,
                    detail => detail.SalesOrderDetailId,
                    line => line.SalesOrderDetailId,
                    (detail, line) => new { detail.DeliveryId, line.ProductId })
                .Any(detail => detail.DeliveryId == item.DeliveryId
                    && detail.ProductId == query.ProductId.Value));
        }

        var transactions =
            from movement in dbContext.InventoryTransactions.AsNoTracking()
            join lot in dbContext.InventoryLots.AsNoTracking() on movement.LotId equals lot.LotId
            select new { movement, lot.ProductId };
        if (warehouseScope is not null)
        {
            transactions = transactions.Where(item => warehouseScope.Contains(item.movement.WarehouseId));
        }
        if (start.HasValue) transactions = transactions.Where(item => item.movement.OccurredAt >= start.Value);
        if (endExclusive.HasValue) transactions = transactions.Where(item => item.movement.OccurredAt < endExclusive.Value);
        if (query.WarehouseId.HasValue)
        {
            transactions = transactions.Where(item => item.movement.WarehouseId == query.WarehouseId.Value);
        }
        if (query.ProductId.HasValue)
        {
            transactions = transactions.Where(item => item.ProductId == query.ProductId.Value);
        }

        var transactionCountRows = await transactions
            .GroupBy(item => item.movement.TransactionType)
            .Select(group => new
            {
                TransactionType = group.Key,
                Count = group.Count()
            })
            .ToListAsync(cancellationToken);
        var transactionCounts = transactionCountRows
            .OrderBy(item => item.TransactionType, StringComparer.Ordinal)
            .Select(item => new ReportTransactionCount(item.TransactionType, item.Count))
            .ToArray();

        var balanceRows =
            from balance in dbContext.InventoryBalances.AsNoTracking()
            join lot in dbContext.InventoryLots.AsNoTracking() on balance.LotId equals lot.LotId
            join product in dbContext.Products.AsNoTracking() on lot.ProductId equals product.ProductId
            join bin in dbContext.WarehouseBins.AsNoTracking() on balance.BinId equals bin.BinId
            join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
            where (warehouseScope == null || warehouseScope.Contains(zone.WarehouseId))
                && (!query.WarehouseId.HasValue || zone.WarehouseId == query.WarehouseId.Value)
                && (!query.ProductId.HasValue || lot.ProductId == query.ProductId.Value)
            select new { balance, lot.ProductId, product.SKU, product.ProductName };

        var balanceCount = await balanceRows.CountAsync(cancellationToken);
        var groupedStock = await balanceRows
            .GroupBy(item => new { item.ProductId, item.SKU, item.ProductName })
            .Select(group => new
            {
                group.Key.ProductId,
                group.Key.SKU,
                group.Key.ProductName,
                QuantityOnHand = group.Sum(item => item.balance.QuantityOnHand),
                QuantityReserved = group.Sum(item => item.balance.QuantityReserved)
            })
            .OrderBy(item => item.SKU)
            .ToListAsync(cancellationToken);
        var productIds = groupedStock.Select(item => item.ProductId).ToArray();
        var baseUnits = await (
            from link in dbContext.ProductUnits.AsNoTracking()
            join unit in dbContext.Units.AsNoTracking() on link.UnitId equals unit.UnitId
            where link.IsBaseUnit && productIds.Contains(link.ProductId)
            select new { link.ProductId, unit.UnitCode })
            .ToDictionaryAsync(item => item.ProductId, item => item.UnitCode, cancellationToken);
        var stockByProduct = groupedStock.Select(item => new ReportProductStock(
            item.ProductId,
            item.SKU,
            item.ProductName,
            baseUnits.GetValueOrDefault(item.ProductId),
            item.QuantityOnHand,
            item.QuantityReserved,
            item.QuantityOnHand - item.QuantityReserved)).ToArray();

        return new ReportOverviewResponse(
            await receipts.CountAsync(cancellationToken),
            await deliveries.CountAsync(cancellationToken),
            balanceCount,
            transactionCounts,
            stockByProduct);
    }

    public async Task<ReceiptReportResponse> GetReceiptsAsync(
        ReceiptReportQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidatePage(query.Page, query.PageSize);
        ValidateRange(query.FromDate, query.ToDate);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        ValidatePositiveFilter(query.SupplierId, "Supplier");
        var status = NormalizeStatus(query.Status, PostedReceiptStatuses);

        var rows =
            from receipt in dbContext.GoodsReceipts.AsNoTracking()
            join order in dbContext.PurchaseOrders.AsNoTracking()
                on receipt.PurchaseOrderId equals order.PurchaseOrderId
            join supplier in dbContext.Suppliers.AsNoTracking() on order.SupplierId equals supplier.SupplierId
            join warehouse in dbContext.Warehouses.AsNoTracking() on receipt.WarehouseId equals warehouse.WarehouseId
            join detail in dbContext.GoodsReceiptDetails.AsNoTracking()
                on receipt.GoodsReceiptId equals detail.GoodsReceiptId
            join product in dbContext.Products.AsNoTracking() on detail.ProductId equals product.ProductId
            join unit in dbContext.Units.AsNoTracking() on detail.UnitId equals unit.UnitId
            where PostedReceiptStatuses.Contains(receipt.Status)
            select new
            {
                receipt.GoodsReceiptId,
                receipt.ReceiptNumber,
                receipt.ReceivedAt,
                receipt.Status,
                PONumber = order.PONumber,
                SupplierId = supplier.SupplierId,
                SupplierCode = supplier.SupplierCode,
                SupplierName = supplier.SupplierName,
                WarehouseId = warehouse.WarehouseId,
                WarehouseCode = warehouse.WarehouseCode,
                WarehouseName = warehouse.WarehouseName,
                ProductId = product.ProductId,
                SKU = product.SKU,
                ProductName = product.ProductName,
                UnitId = unit.UnitId,
                UnitCode = unit.UnitCode,
                detail.ReceivedQuantity,
                detail.AcceptedQuantity,
                detail.RejectedQuantity
            };

        var (start, endExclusive) = GetDateRange(query.FromDate, query.ToDate);
        if (start.HasValue) rows = rows.Where(item => item.ReceivedAt >= start.Value);
        if (endExclusive.HasValue) rows = rows.Where(item => item.ReceivedAt < endExclusive.Value);
        if (warehouseScope is not null) rows = rows.Where(item => warehouseScope.Contains(item.WarehouseId));
        if (query.WarehouseId.HasValue) rows = rows.Where(item => item.WarehouseId == query.WarehouseId.Value);
        if (query.ProductId.HasValue) rows = rows.Where(item => item.ProductId == query.ProductId.Value);
        if (query.SupplierId.HasValue) rows = rows.Where(item => item.SupplierId == query.SupplierId.Value);
        if (status is not null) rows = rows.Where(item => item.Status == status);

        var totalCount = await rows.CountAsync(cancellationToken);
        var quantityRows = await rows
            .GroupBy(item => new { item.UnitId, item.UnitCode })
            .Select(group => new
            {
                group.Key.UnitId,
                group.Key.UnitCode,
                ReceivedQuantity = group.Sum(item => item.ReceivedQuantity),
                AcceptedQuantity = group.Sum(item => item.AcceptedQuantity),
                RejectedQuantity = group.Sum(item => item.RejectedQuantity)
            })
            .OrderBy(item => item.UnitCode)
            .ToListAsync(cancellationToken);
        var quantitiesByUnit = quantityRows.Select(item => new ReportUnitQuantitySummary(
            item.UnitId,
            item.UnitCode,
            item.ReceivedQuantity,
            item.AcceptedQuantity,
            item.RejectedQuantity,
            0)).ToArray();
        var pageRows = await rows
            .OrderByDescending(item => item.ReceivedAt)
            .ThenByDescending(item => item.GoodsReceiptId)
            .ThenBy(item => item.ProductId)
            .Skip(GetOffset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = pageRows.Select(item => new ReceiptReportRow(
            item.GoodsReceiptId,
            item.ReceiptNumber,
            item.ReceivedAt,
            item.Status,
            item.PONumber,
            item.SupplierId,
            item.SupplierCode,
            item.SupplierName,
            item.WarehouseId,
            item.WarehouseCode,
            item.WarehouseName,
            item.ProductId,
            item.SKU,
            item.ProductName,
            item.UnitId,
            item.UnitCode,
            item.ReceivedQuantity,
            item.AcceptedQuantity,
            item.RejectedQuantity)).ToArray();

        return new ReceiptReportResponse(items, query.Page, query.PageSize, totalCount, quantitiesByUnit);
    }

    public async Task<ShipmentReportResponse> GetShipmentsAsync(
        ShipmentReportQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidatePage(query.Page, query.PageSize);
        ValidateRange(query.FromDate, query.ToDate);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        ValidatePositiveFilter(query.CustomerId, "Customer");
        var status = NormalizeStatus(query.Status, ShippedDeliveryStatuses);

        var rows =
            from delivery in dbContext.Deliveries.AsNoTracking()
            join order in dbContext.SalesOrders.AsNoTracking() on delivery.SalesOrderId equals order.SalesOrderId
            join customer in dbContext.Customers.AsNoTracking() on order.CustomerId equals customer.CustomerId
            join warehouse in dbContext.Warehouses.AsNoTracking() on delivery.WarehouseId equals warehouse.WarehouseId
            join detail in dbContext.DeliveryDetails.AsNoTracking() on delivery.DeliveryId equals detail.DeliveryId
            join orderLine in dbContext.SalesOrderDetails.AsNoTracking()
                on detail.SalesOrderDetailId equals orderLine.SalesOrderDetailId
            join product in dbContext.Products.AsNoTracking() on orderLine.ProductId equals product.ProductId
            join unit in dbContext.Units.AsNoTracking() on orderLine.UnitId equals unit.UnitId
            where ShippedDeliveryStatuses.Contains(delivery.Status) && delivery.ShippedAt.HasValue
            select new
            {
                delivery.DeliveryId,
                delivery.DeliveryNumber,
                ShippedAt = delivery.ShippedAt!.Value,
                DeliveryStatus = delivery.Status,
                order.SalesOrderNumber,
                CustomerId = customer.CustomerId,
                CustomerCode = customer.CustomerCode,
                CustomerName = customer.CustomerName,
                WarehouseId = warehouse.WarehouseId,
                WarehouseCode = warehouse.WarehouseCode,
                WarehouseName = warehouse.WarehouseName,
                ProductId = product.ProductId,
                SKU = product.SKU,
                ProductName = product.ProductName,
                UnitId = unit.UnitId,
                UnitCode = unit.UnitCode,
                ShippedQuantity = detail.Quantity
            };

        var (start, endExclusive) = GetDateRange(query.FromDate, query.ToDate);
        if (start.HasValue) rows = rows.Where(item => item.ShippedAt >= start.Value);
        if (endExclusive.HasValue) rows = rows.Where(item => item.ShippedAt < endExclusive.Value);
        if (warehouseScope is not null) rows = rows.Where(item => warehouseScope.Contains(item.WarehouseId));
        if (query.WarehouseId.HasValue) rows = rows.Where(item => item.WarehouseId == query.WarehouseId.Value);
        if (query.ProductId.HasValue) rows = rows.Where(item => item.ProductId == query.ProductId.Value);
        if (query.CustomerId.HasValue) rows = rows.Where(item => item.CustomerId == query.CustomerId.Value);
        if (status is not null) rows = rows.Where(item => item.DeliveryStatus == status);

        var totalCount = await rows.CountAsync(cancellationToken);
        var quantityRows = await rows
            .GroupBy(item => new { item.UnitId, item.UnitCode })
            .Select(group => new
            {
                group.Key.UnitId,
                group.Key.UnitCode,
                ShippedQuantity = group.Sum(item => item.ShippedQuantity)
            })
            .OrderBy(item => item.UnitCode)
            .ToListAsync(cancellationToken);
        var quantitiesByUnit = quantityRows.Select(item => new ReportUnitQuantitySummary(
            item.UnitId,
            item.UnitCode,
            0,
            0,
            0,
            item.ShippedQuantity)).ToArray();
        var pageRows = await rows
            .OrderByDescending(item => item.ShippedAt)
            .ThenByDescending(item => item.DeliveryId)
            .ThenBy(item => item.ProductId)
            .Skip(GetOffset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = pageRows.Select(item => new ShipmentReportRow(
            item.DeliveryId,
            item.DeliveryNumber,
            item.ShippedAt,
            item.DeliveryStatus,
            item.SalesOrderNumber,
            item.CustomerId,
            item.CustomerCode,
            item.CustomerName,
            item.WarehouseId,
            item.WarehouseCode,
            item.WarehouseName,
            item.ProductId,
            item.SKU,
            item.ProductName,
            item.UnitId,
            item.UnitCode,
            item.ShippedQuantity)).ToArray();

        return new ShipmentReportResponse(items, query.Page, query.PageSize, totalCount, quantitiesByUnit);
    }

    public async Task<ReportPage<StockAlertRow>> GetStockAlertsAsync(
        StockAlertQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidatePage(query.Page, query.PageSize);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        var quantityBasis = NormalizeQuantityBasis(query.QuantityBasis);

        var balances =
            from balance in dbContext.InventoryBalances.AsNoTracking()
            join lot in dbContext.InventoryLots.AsNoTracking() on balance.LotId equals lot.LotId
            join bin in dbContext.WarehouseBins.AsNoTracking() on balance.BinId equals bin.BinId
            join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
            group new { balance, lot } by new { lot.ProductId, zone.WarehouseId } into grouped
            select new
            {
                ProductId = (int?)grouped.Key.ProductId,
                WarehouseId = (int?)grouped.Key.WarehouseId,
                QuantityOnHand = (decimal?)grouped.Sum(item => item.balance.QuantityOnHand),
                QuantityReserved = (decimal?)grouped.Sum(item => item.balance.QuantityReserved)
            };

        var policies =
            from policy in dbContext.ProductWarehousePolicies.AsNoTracking()
            join product in dbContext.Products.AsNoTracking() on policy.ProductId equals product.ProductId
            join warehouse in dbContext.Warehouses.AsNoTracking() on policy.WarehouseId equals warehouse.WarehouseId
            join balance in balances
                on new { ProductId = (int?)policy.ProductId, WarehouseId = (int?)policy.WarehouseId }
                equals new { balance.ProductId, balance.WarehouseId } into balancesForPolicy
            from balance in balancesForPolicy.DefaultIfEmpty()
            where (warehouseScope == null || warehouseScope.Contains(policy.WarehouseId))
                && (!query.WarehouseId.HasValue || policy.WarehouseId == query.WarehouseId.Value)
                && (!query.ProductId.HasValue || policy.ProductId == query.ProductId.Value)
            select new
            {
                policy.ProductId,
                product.SKU,
                product.ProductName,
                policy.WarehouseId,
                warehouse.WarehouseCode,
                warehouse.WarehouseName,
                policy.MinQuantity,
                policy.MaxQuantity,
                policy.SafetyQuantity,
                QuantityOnHand = balance.QuantityOnHand ?? 0m,
                QuantityReserved = balance.QuantityReserved ?? 0m,
                Quantity = quantityBasis == "OnHand"
                    ? balance.QuantityOnHand ?? 0m
                    : (balance.QuantityOnHand ?? 0m) - (balance.QuantityReserved ?? 0m)
            };

        var alerts = policies.Where(item => item.MinQuantity > 0 && item.Quantity < item.MinQuantity)
            .Select(item => new
            {
                AlertType = "BelowMinimum",
                QuantityBasis = quantityBasis,
                item.ProductId,
                item.SKU,
                item.ProductName,
                item.WarehouseId,
                item.WarehouseCode,
                item.WarehouseName,
                item.Quantity,
                Threshold = (decimal?)item.MinQuantity
            })
            .Concat(policies.Where(item => item.SafetyQuantity > 0 && item.Quantity < item.SafetyQuantity)
                .Select(item => new
                {
                    AlertType = "BelowSafety",
                    QuantityBasis = quantityBasis,
                    item.ProductId,
                    item.SKU,
                    item.ProductName,
                    item.WarehouseId,
                    item.WarehouseCode,
                    item.WarehouseName,
                    item.Quantity,
                    Threshold = (decimal?)item.SafetyQuantity
                }))
            .Concat(policies.Where(item => item.MaxQuantity.HasValue && item.Quantity > item.MaxQuantity.Value)
                .Select(item => new
                {
                    AlertType = "AboveMaximum",
                    QuantityBasis = quantityBasis,
                    item.ProductId,
                    item.SKU,
                    item.ProductName,
                    item.WarehouseId,
                    item.WarehouseCode,
                    item.WarehouseName,
                    item.Quantity,
                    Threshold = item.MaxQuantity
                }));

        var totalCount = await alerts.CountAsync(cancellationToken);
        var alertRows = await alerts
            .OrderBy(item => item.AlertType)
            .ThenBy(item => item.WarehouseCode)
            .ThenBy(item => item.SKU)
            .Skip(GetOffset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = alertRows.Select(item => new StockAlertRow(
            item.AlertType,
            item.QuantityBasis,
            item.ProductId,
            item.SKU,
            item.ProductName,
            item.WarehouseId,
            item.WarehouseCode,
            item.WarehouseName,
            item.Quantity,
            item.Threshold)).ToArray();
        return new ReportPage<StockAlertRow>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<ReportPage<ExpiryAlertRow>> GetExpiryAlertsAsync(
        ExpiryAlertQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidatePage(query.Page, query.PageSize);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        var quantityBasis = NormalizeQuantityBasis(query.QuantityBasis);
        var asOfDate = query.AsOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var expiryLimit = query.ExpiryWithinDays.HasValue
            ? asOfDate.AddDays(query.ExpiryWithinDays.Value)
            : (DateOnly?)null;

        var quantities =
            from balance in dbContext.InventoryBalances.AsNoTracking()
            join lot in dbContext.InventoryLots.AsNoTracking() on balance.LotId equals lot.LotId
            join bin in dbContext.WarehouseBins.AsNoTracking() on balance.BinId equals bin.BinId
            join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
            group new { balance, lot } by new { lot.LotId, lot.ProductId, zone.WarehouseId } into grouped
            select new
            {
                grouped.Key.LotId,
                grouped.Key.ProductId,
                grouped.Key.WarehouseId,
                QuantityOnHand = grouped.Sum(item => item.balance.QuantityOnHand),
                QuantityReserved = grouped.Sum(item => item.balance.QuantityReserved)
            };

        var rows =
            from quantity in quantities
            join lot in dbContext.InventoryLots.AsNoTracking() on quantity.LotId equals lot.LotId
            join product in dbContext.Products.AsNoTracking() on quantity.ProductId equals product.ProductId
            join warehouse in dbContext.Warehouses.AsNoTracking() on quantity.WarehouseId equals warehouse.WarehouseId
            where lot.ExpiryDate.HasValue
                && (warehouseScope == null || warehouseScope.Contains(quantity.WarehouseId))
                && (!query.WarehouseId.HasValue || quantity.WarehouseId == query.WarehouseId.Value)
                && (!query.ProductId.HasValue || quantity.ProductId == query.ProductId.Value)
                && (quantityBasis == "OnHand"
                    ? quantity.QuantityOnHand > 0
                    : quantity.QuantityOnHand > quantity.QuantityReserved)
                && (lot.ExpiryDate.Value < asOfDate
                    || (expiryLimit.HasValue
                        && lot.ExpiryDate.Value >= asOfDate
                        && lot.ExpiryDate.Value <= expiryLimit.Value))
            select new
            {
                AlertType = lot.ExpiryDate.Value < asOfDate ? "Expired" : "ExpiringSoon",
                product.ProductId,
                product.SKU,
                product.ProductName,
                lot.LotId,
                lot.LotCode,
                quantity.WarehouseId,
                warehouse.WarehouseCode,
                warehouse.WarehouseName,
                ExpiryDate = lot.ExpiryDate.Value,
                quantity.QuantityOnHand,
                quantity.QuantityReserved
            };

        var totalCount = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderBy(item => item.ExpiryDate)
            .ThenBy(item => item.WarehouseCode)
            .ThenBy(item => item.SKU)
            .Skip(GetOffset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = page.Select(item => new ExpiryAlertRow(
            item.AlertType,
            quantityBasis,
            item.ProductId,
            item.SKU,
            item.ProductName,
            item.LotId,
            item.LotCode,
            item.WarehouseId,
            item.WarehouseCode,
            item.WarehouseName,
            item.ExpiryDate,
            item.ExpiryDate.DayNumber - asOfDate.DayNumber,
            item.QuantityOnHand,
            item.QuantityReserved,
            item.QuantityOnHand - item.QuantityReserved)).ToArray();

        return new ReportPage<ExpiryAlertRow>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<ReportPage<SlowMovingRow>> GetSlowMovingAsync(
        SlowMovingQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidatePage(query.Page, query.PageSize);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        var asOfDate = query.AsOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var cutoff = asOfDate.AddDays(-query.InactiveDays).ToDateTime(TimeOnly.MinValue);

        var balances =
            from balance in dbContext.InventoryBalances.AsNoTracking()
            join lot in dbContext.InventoryLots.AsNoTracking() on balance.LotId equals lot.LotId
            join bin in dbContext.WarehouseBins.AsNoTracking() on balance.BinId equals bin.BinId
            join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
            group new { balance, lot } by new { lot.LotId, lot.ProductId, zone.WarehouseId } into grouped
            select new
            {
                grouped.Key.LotId,
                grouped.Key.ProductId,
                grouped.Key.WarehouseId,
                QuantityOnHand = grouped.Sum(item => item.balance.QuantityOnHand),
                QuantityReserved = grouped.Sum(item => item.balance.QuantityReserved)
            };

        var lastMovements = dbContext.InventoryTransactions.AsNoTracking()
            .Where(item => item.TransactionType != "TransferIn" && item.TransactionType != "TransferOut")
            .GroupBy(item => new { item.LotId, item.WarehouseId })
            .Select(group => new
            {
                group.Key.LotId,
                group.Key.WarehouseId,
                LastMovementAt = (DateTime?)group.Max(item => item.OccurredAt)
            });

        var rows =
            from balance in balances
            join product in dbContext.Products.AsNoTracking() on balance.ProductId equals product.ProductId
            join lot in dbContext.InventoryLots.AsNoTracking() on balance.LotId equals lot.LotId
            join warehouse in dbContext.Warehouses.AsNoTracking() on balance.WarehouseId equals warehouse.WarehouseId
            join movement in lastMovements
                on new { balance.LotId, balance.WarehouseId }
                equals new { movement.LotId, movement.WarehouseId } into movementRows
            from movement in movementRows.DefaultIfEmpty()
            where balance.QuantityOnHand > 0
                && (warehouseScope == null || warehouseScope.Contains(balance.WarehouseId))
                && (!query.WarehouseId.HasValue || balance.WarehouseId == query.WarehouseId.Value)
                && (!query.ProductId.HasValue || balance.ProductId == query.ProductId.Value)
                && (movement.LastMovementAt == null || movement.LastMovementAt < cutoff)
            select new
            {
                balance.ProductId,
                product.SKU,
                product.ProductName,
                balance.LotId,
                lot.LotCode,
                balance.WarehouseId,
                warehouse.WarehouseCode,
                warehouse.WarehouseName,
                balance.QuantityOnHand,
                balance.QuantityReserved,
                movement.LastMovementAt
            };

        var totalCount = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderBy(item => item.LastMovementAt)
            .ThenBy(item => item.WarehouseCode)
            .ThenBy(item => item.SKU)
            .Skip(GetOffset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = page.Select(item => new SlowMovingRow(
            item.ProductId,
            item.SKU,
            item.ProductName,
            item.LotId,
            item.LotCode,
            item.WarehouseId,
            item.WarehouseCode,
            item.WarehouseName,
            item.QuantityOnHand,
            item.QuantityReserved,
            item.QuantityOnHand - item.QuantityReserved,
            item.LastMovementAt,
            item.LastMovementAt.HasValue
                ? asOfDate.DayNumber - DateOnly.FromDateTime(item.LastMovementAt.Value).DayNumber
                : null)).ToArray();

        return new ReportPage<SlowMovingRow>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<ReportPage<StockCountReportRow>> GetStockCountsAsync(
        StockCountReportQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null)
    {
        ValidatePage(query.Page, query.PageSize);
        ValidateRange(query.FromDate, query.ToDate);
        ValidatePositiveFilter(query.WarehouseId, "Warehouse");
        ValidatePositiveFilter(query.ProductId, "Product");
        var status = NormalizeStatus(query.Status, CompletedStockCountStatuses);
        var (start, endExclusive) = GetDateRange(query.FromDate, query.ToDate);

        var rows =
            from count in dbContext.StockCounts.AsNoTracking()
            join warehouse in dbContext.Warehouses.AsNoTracking() on count.WarehouseId equals warehouse.WarehouseId
            join detail in dbContext.StockCountDetails.AsNoTracking() on count.StockCountId equals detail.StockCountId
            join lot in dbContext.InventoryLots.AsNoTracking() on detail.LotId equals lot.LotId
            join product in dbContext.Products.AsNoTracking() on lot.ProductId equals product.ProductId
            join bin in dbContext.WarehouseBins.AsNoTracking() on detail.BinId equals bin.BinId
            where CompletedStockCountStatuses.Contains(count.Status)
            select new
            {
                count.StockCountId,
                count.StockCountNumber,
                count.CountDate,
                count.Status,
                WarehouseId = warehouse.WarehouseId,
                WarehouseCode = warehouse.WarehouseCode,
                WarehouseName = warehouse.WarehouseName,
                detail.StockCountDetailId,
                LotId = lot.LotId,
                LotCode = lot.LotCode,
                ProductId = product.ProductId,
                SKU = product.SKU,
                ProductName = product.ProductName,
                BinId = bin.BinId,
                BinCode = bin.BinCode,
                detail.SystemQuantity,
                detail.ActualQuantity,
                detail.DifferenceQuantity
            };

        if (start.HasValue) rows = rows.Where(item => item.CountDate >= start.Value);
        if (endExclusive.HasValue) rows = rows.Where(item => item.CountDate < endExclusive.Value);
        if (warehouseScope is not null) rows = rows.Where(item => warehouseScope.Contains(item.WarehouseId));
        if (query.WarehouseId.HasValue) rows = rows.Where(item => item.WarehouseId == query.WarehouseId.Value);
        if (query.ProductId.HasValue) rows = rows.Where(item => item.ProductId == query.ProductId.Value);
        if (status is not null) rows = rows.Where(item => item.Status == status);

        var totalCount = await rows.CountAsync(cancellationToken);
        var pageRows = await rows
            .OrderByDescending(item => item.CountDate)
            .ThenByDescending(item => item.StockCountId)
            .ThenBy(item => item.StockCountDetailId)
            .Skip(GetOffset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = pageRows.Select(item => new StockCountReportRow(
            item.StockCountId,
            item.StockCountNumber,
            item.CountDate,
            item.Status,
            item.WarehouseId,
            item.WarehouseCode,
            item.WarehouseName,
            item.StockCountDetailId,
            item.LotId,
            item.LotCode,
            item.ProductId,
            item.SKU,
            item.ProductName,
            item.BinId,
            item.BinCode,
            item.SystemQuantity,
            item.ActualQuantity,
            item.DifferenceQuantity)).ToArray();

        return new ReportPage<StockCountReportRow>(items, query.Page, query.PageSize, totalCount);
    }

    private static void ValidateRange(DateOnly? fromDate, DateOnly? toDate)
    {
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            throw new ReportQueryException("The from date must not be later than the to date.");
        }
    }

    private static void ValidatePositiveFilter(int? value, string name)
    {
        if (value.HasValue && value.Value <= 0)
        {
            throw new ReportQueryException($"{name} identifier must be positive.");
        }
    }

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaximumPageSize)
        {
            throw new ReportQueryException($"Page must be positive and page size must be between 1 and {MaximumPageSize}.");
        }
    }

    private static string? NormalizeStatus(string? status, IReadOnlyCollection<string> allowedStatuses)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        var normalized = status.Trim();
        return allowedStatuses.FirstOrDefault(item =>
            string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase))
            ?? throw new ReportQueryException("The requested document status is not a completed report status.");
    }

    private static string NormalizeQuantityBasis(string? basis)
    {
        return basis?.Trim().ToUpperInvariant() switch
        {
            "ONHAND" => "OnHand",
            "AVAILABLE" => "Available",
            _ => throw new ReportQueryException("Quantity basis must be OnHand or Available.")
        };
    }

    private static (DateTime? Start, DateTime? EndExclusive) GetDateRange(DateOnly? fromDate, DateOnly? toDate)
    {
        return (
            fromDate?.ToDateTime(TimeOnly.MinValue),
            toDate.HasValue && toDate.Value < DateOnly.MaxValue
                ? toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue)
                : null);
    }

    private static int GetOffset(int page, int pageSize)
    {
        return (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
    }
}
