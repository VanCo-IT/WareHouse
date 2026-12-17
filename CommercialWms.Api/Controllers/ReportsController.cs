using CommercialWms.Api.Contracts.Reports;
using CommercialWms.Api.Services;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/reports")]
public sealed class ReportsController(
    IReportsService reportsService,
    WarehouseScopeAuthorizationService warehouseAuthorization,
    ILogger<ReportsController> logger) : ControllerBase
{
    [HttpGet("overview")]
    [ProducesResponseType(typeof(ReportOverviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReportOverviewResponse>> GetOverview(
        [FromQuery] ReportRangeQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetOverviewAsync(query, cancellationToken, scope));
    }

    [HttpGet("receipts")]
    [ProducesResponseType(typeof(ReceiptReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReceiptReportResponse>> GetReceipts(
        [FromQuery] ReceiptReportQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetReceiptsAsync(query, cancellationToken, scope));
    }

    [HttpGet("shipments")]
    [ProducesResponseType(typeof(ShipmentReportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ShipmentReportResponse>> GetShipments(
        [FromQuery] ShipmentReportQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetShipmentsAsync(query, cancellationToken, scope));
    }

    [HttpGet("stock-alerts")]
    [ProducesResponseType(typeof(ReportPage<StockAlertRow>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReportPage<StockAlertRow>>> GetStockAlerts(
        [FromQuery] StockAlertQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetStockAlertsAsync(query, cancellationToken, scope));
    }

    [HttpGet("expiry-alerts")]
    [ProducesResponseType(typeof(ReportPage<ExpiryAlertRow>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReportPage<ExpiryAlertRow>>> GetExpiryAlerts(
        [FromQuery] ExpiryAlertQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetExpiryAlertsAsync(query, cancellationToken, scope));
    }

    [HttpGet("slow-moving")]
    [ProducesResponseType(typeof(ReportPage<SlowMovingRow>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReportPage<SlowMovingRow>>> GetSlowMoving(
        [FromQuery] SlowMovingQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetSlowMovingAsync(query, cancellationToken, scope));
    }

    [HttpGet("stock-counts")]
    [ProducesResponseType(typeof(ReportPage<StockCountReportRow>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReportPage<StockCountReportRow>>> GetStockCounts(
        [FromQuery] StockCountReportQuery query,
        CancellationToken cancellationToken)
    {
        return RunScoped(scope => reportsService.GetStockCountsAsync(query, cancellationToken, scope));
    }

    private async Task<ActionResult<T>> RunScoped<T>(Func<int[]?, Task<T>> operation)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 })
        {
            return Forbid();
        }

        return await Run(() => operation(warehouseScope));
    }

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (ReportQueryException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid report filter",
                Detail = exception.Message,
                Instance = HttpContext.Request.Path
            });
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Unexpected report query failure for {ReportPath}",
                HttpContext.Request.Path);
            return StatusCode(StatusCodes.Status500InternalServerError, new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Report query failed",
                Detail = "The report could not be generated. Please try again or contact a system administrator.",
                Instance = HttpContext.Request.Path
            });
        }
    }
}
