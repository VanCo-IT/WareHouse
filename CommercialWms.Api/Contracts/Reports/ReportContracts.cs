using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Reports;

public sealed record ReportPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ReportOverviewResponse(
    int PostedReceiptCount,
    int ShippedDeliveryCount,
    int InventoryBalanceCount,
    IReadOnlyList<ReportTransactionCount> Transactions,
    IReadOnlyList<ReportProductStock> StockByProduct);

public sealed record ReportTransactionCount(string TransactionType, int Count);

public sealed record ReportProductStock(
    int ProductId,
    string SKU,
    string ProductName,
    string? BaseUnitCode,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal QuantityAvailable);

public sealed record ReceiptReportRow(
    long GoodsReceiptId,
    string ReceiptNumber,
    DateTime ReceivedAt,
    string Status,
    string PONumber,
    int SupplierId,
    string SupplierCode,
    string SupplierName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int ProductId,
    string SKU,
    string ProductName,
    int UnitId,
    string UnitCode,
    decimal ReceivedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity);

public sealed record ShipmentReportRow(
    long DeliveryId,
    string DeliveryNumber,
    DateTime ShippedAt,
    string DeliveryStatus,
    string SalesOrderNumber,
    int CustomerId,
    string CustomerCode,
    string CustomerName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int ProductId,
    string SKU,
    string ProductName,
    int UnitId,
    string UnitCode,
    decimal ShippedQuantity);

public sealed record ReportUnitQuantitySummary(
    int UnitId,
    string UnitCode,
    decimal ReceivedQuantity,
    decimal AcceptedQuantity,
    decimal RejectedQuantity,
    decimal ShippedQuantity);

public sealed record ReceiptReportResponse(
    IReadOnlyList<ReceiptReportRow> Items,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<ReportUnitQuantitySummary> QuantitiesByUnit);

public sealed record ShipmentReportResponse(
    IReadOnlyList<ShipmentReportRow> Items,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<ReportUnitQuantitySummary> QuantitiesByUnit);

public sealed record StockAlertRow(
    string AlertType,
    string QuantityBasis,
    int ProductId,
    string SKU,
    string ProductName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal Quantity,
    decimal? Threshold);

public sealed record ExpiryAlertRow(
    string AlertType,
    string QuantityBasis,
    int ProductId,
    string SKU,
    string ProductName,
    long LotId,
    string LotCode,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    DateOnly ExpiryDate,
    int DaysUntilExpiry,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal QuantityAvailable);

public sealed record SlowMovingRow(
    int ProductId,
    string SKU,
    string ProductName,
    long LotId,
    string LotCode,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal QuantityAvailable,
    DateTime? LastNonTransferMovementAt,
    int? DaysSinceLastMovement);

public sealed record StockCountReportRow(
    long StockCountId,
    string StockCountNumber,
    DateTime CountDate,
    string Status,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    long StockCountDetailId,
    long LotId,
    string LotCode,
    int ProductId,
    string SKU,
    string ProductName,
    int BinId,
    string BinCode,
    decimal SystemQuantity,
    decimal? ActualQuantity,
    decimal? DifferenceQuantity);

public record ReportRangeQuery
{
    [DataType(DataType.Date)]
    public DateOnly? FromDate { get; init; }

    [DataType(DataType.Date)]
    public DateOnly? ToDate { get; init; }

    [Range(1, int.MaxValue)]
    public int? WarehouseId { get; init; }

    [Range(1, int.MaxValue)]
    public int? ProductId { get; init; }
}

public sealed record ReceiptReportQuery : ReportRangeQuery
{
    [Range(1, int.MaxValue)]
    public int? SupplierId { get; init; }

    [StringLength(20)]
    public string? Status { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}

public sealed record ShipmentReportQuery : ReportRangeQuery
{
    [Range(1, int.MaxValue)]
    public int? CustomerId { get; init; }

    [StringLength(20)]
    public string? Status { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}

public sealed record StockAlertQuery
{
    [Range(1, int.MaxValue)]
    public int? WarehouseId { get; init; }

    [Range(1, int.MaxValue)]
    public int? ProductId { get; init; }

    [RegularExpression("^(OnHand|Available)$")]
    public string QuantityBasis { get; init; } = "Available";

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}

public sealed record ExpiryAlertQuery
{
    public DateOnly? AsOfDate { get; init; }

    [Range(1, int.MaxValue)]
    public int? WarehouseId { get; init; }

    [Range(1, int.MaxValue)]
    public int? ProductId { get; init; }

    [Range(0, 3650)]
    public int? ExpiryWithinDays { get; init; }

    [RegularExpression("^(OnHand|Available)$")]
    public string QuantityBasis { get; init; } = "Available";

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}

public sealed record SlowMovingQuery
{
    [Range(1, int.MaxValue)]
    public int? WarehouseId { get; init; }

    [Range(1, int.MaxValue)]
    public int? ProductId { get; init; }

    [Range(1, 3650)]
    public int InactiveDays { get; init; } = 90;

    [DataType(DataType.Date)]
    public DateOnly? AsOfDate { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}

public sealed record StockCountReportQuery : ReportRangeQuery
{
    [StringLength(20)]
    public string? Status { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}
