using CommercialWms.Api.Contracts.Reports;

namespace CommercialWms.Api.Services;

public interface IReportsService
{
    Task<ReportOverviewResponse> GetOverviewAsync(
        ReportRangeQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);

    Task<ReceiptReportResponse> GetReceiptsAsync(
        ReceiptReportQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);

    Task<ShipmentReportResponse> GetShipmentsAsync(
        ShipmentReportQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);

    Task<ReportPage<StockAlertRow>> GetStockAlertsAsync(
        StockAlertQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);

    Task<ReportPage<ExpiryAlertRow>> GetExpiryAlertsAsync(
        ExpiryAlertQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);

    Task<ReportPage<SlowMovingRow>> GetSlowMovingAsync(
        SlowMovingQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);

    Task<ReportPage<StockCountReportRow>> GetStockCountsAsync(
        StockCountReportQuery query,
        CancellationToken cancellationToken,
        int[]? warehouseScope = null);
}
