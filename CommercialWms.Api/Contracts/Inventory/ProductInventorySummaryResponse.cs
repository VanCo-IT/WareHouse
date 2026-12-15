namespace CommercialWms.Api.Contracts.Inventory;

public sealed record ProductInventorySummaryResponse(
    int ProductId,
    string? BaseUnitCode,
    string? BaseUnitName,
    decimal? TotalOnHand,
    decimal? TotalReserved,
    decimal? TotalAvailable,
    IReadOnlyList<ProductWarehouseStockResponse> Warehouses);

public sealed record ProductWarehouseStockResponse(
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal QuantityAvailable);
