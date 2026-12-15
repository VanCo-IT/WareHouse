using CommercialWms.Api.Contracts.Inventory;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/inventory")]
public sealed class InventoryController(
    IInventoryService inventoryService,
    WarehouseScopeAuthorizationService warehouseAuthorization) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(InventoryStockPageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<InventoryStockPageResponse>> GetStock(
        [FromQuery] string? search,
        [FromQuery] int? warehouseId,
        [FromQuery] int? productId,
        [FromQuery] int? binId,
        [FromQuery] bool availableOnly = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 }
            || (warehouseId.HasValue && !warehouseAuthorization.HasWarehouseRole(User, warehouseId.Value))
            || (binId.HasValue && !await warehouseAuthorization.CanAccessBinAsync(User, binId.Value, cancellationToken)))
        {
            return Forbid();
        }
        return await Run(() => inventoryService.GetStockAsync(
            search,
            warehouseId,
            productId,
            binId,
            availableOnly,
            page,
            pageSize,
            cancellationToken,
            warehouseScope));
    }

    [HttpGet("products/{productId:int}/summary")]
    [ProducesResponseType(typeof(ProductInventorySummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductInventorySummaryResponse>> GetProductStockSummary(
        int productId,
        CancellationToken cancellationToken)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 })
        {
            return Forbid();
        }

        return await Run(() => inventoryService.GetProductStockSummaryAsync(
            productId,
            cancellationToken,
            warehouseScope));
    }

    [HttpGet("transactions")]
    [ProducesResponseType(typeof(InventoryTransactionPageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<InventoryTransactionPageResponse>> GetTransactions(
        [FromQuery] int? warehouseId,
        [FromQuery] int? productId,
        [FromQuery] string? transactionType,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 }
            || (warehouseId.HasValue && !warehouseAuthorization.HasWarehouseRole(User, warehouseId.Value)))
        {
            return Forbid();
        }
        return await Run(() => inventoryService.GetTransactionsAsync(
            warehouseId,
            productId,
            transactionType,
            fromDate,
            toDate,
            page,
            pageSize,
            cancellationToken,
            warehouseScope));
    }

    [HttpPost("adjustments")]
    [ProducesResponseType(typeof(InventoryTransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InventoryTransactionResponse>> CreateAdjustment(
        [FromBody] CreateInventoryAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessStockAdjustmentAsync(
                User,
                request.LotId,
                request.BinId,
                cancellationToken))
        {
            return Forbid();
        }
        try
        {
            var response = await inventoryService.CreateAdjustmentAsync(
                request with { CreatedByEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
                cancellationToken);
            return CreatedAtAction(nameof(GetTransactions), new { page = 1, pageSize = 25 }, response);
        }
        catch (InventoryOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPost("transfers")]
    [ProducesResponseType(typeof(IReadOnlyList<InventoryTransactionResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<InventoryTransactionResponse>>> CreateTransfer(
        [FromBody] CreateInventoryTransferRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessTransferAsync(
                User,
                request.SourceBinId,
                request.DestinationBinId,
                cancellationToken))
        {
            return Forbid();
        }
        try
        {
            var response = await inventoryService.CreateTransferAsync(
                request with { CreatedByEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
                cancellationToken);
            return CreatedAtAction(nameof(GetTransactions), new { page = 1, pageSize = 25 }, response);
        }
        catch (InventoryOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (InventoryOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    private ObjectResult ToProblem(InventoryOperationException exception)
    {
        return new ObjectResult(new ProblemDetails
        {
            Status = exception.StatusCode,
            Title = exception.Title,
            Detail = exception.Message,
            Instance = HttpContext.Request.Path
        })
        {
            StatusCode = exception.StatusCode
        };
    }
}
