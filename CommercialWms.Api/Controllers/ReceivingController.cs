using CommercialWms.Api.Contracts.Receiving;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class ReceivingController(
    IReceivingService receivingService,
    WarehouseScopeAuthorizationService warehouseAuthorization) : ControllerBase
{
    [HttpGet("purchase-orders")]
    [ProducesResponseType(typeof(IReadOnlyList<PurchaseOrderResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PurchaseOrderResponse>>> GetPurchaseOrders(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        if (warehouseAuthorization.IsAdmin(User))
        {
            return await Run(() => receivingService.GetPurchaseOrdersAsync(status, cancellationToken));
        }

        if (!warehouseAuthorization.HasAnyWarehouseRole(User, WarehouseAssignmentRoles.Staff)
            || (!string.IsNullOrWhiteSpace(status)
                && status is not ("Approved" or "PartiallyReceived")))
        {
            return Forbid();
        }

        return await Run(async () =>
        {
            if (!string.IsNullOrWhiteSpace(status))
            {
                return await receivingService.GetPurchaseOrdersAsync(status, cancellationToken);
            }

            var approved = await receivingService.GetPurchaseOrdersAsync("Approved", cancellationToken);
            var partiallyReceived = await receivingService.GetPurchaseOrdersAsync(
                "PartiallyReceived",
                cancellationToken);
            return approved.Concat(partiallyReceived).ToArray();
        });
    }

    [HttpGet("purchase-orders/{id:long}")]
    [ProducesResponseType(typeof(PurchaseOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PurchaseOrderResponse>> GetPurchaseOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }
        return await Run(() => receivingService.GetPurchaseOrderAsync(id, cancellationToken));
    }

    [HttpPost("purchase-orders")]
    [ProducesResponseType(typeof(PurchaseOrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PurchaseOrderResponse>> CreatePurchaseOrder(
        [FromBody] CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }
        try
        {
            var response = await receivingService.CreatePurchaseOrderAsync(
                request with { CreatedByEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
                cancellationToken,
                AuditActor.FromClaimsPrincipal(User));
            return CreatedAtAction(nameof(GetPurchaseOrder), new { id = response.PurchaseOrderId }, response);
        }
        catch (ReceivingOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPost("purchase-orders/{id:long}/submit")]
    [ProducesResponseType(typeof(PurchaseOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PurchaseOrderResponse>> SubmitPurchaseOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }
        return await Run(() => receivingService.SubmitPurchaseOrderAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("purchase-orders/{id:long}/approve")]
    [ProducesResponseType(typeof(PurchaseOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PurchaseOrderResponse>> ApprovePurchaseOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }
        return await Run(() => receivingService.ApprovePurchaseOrderAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("purchase-orders/{id:long}/cancel")]
    [ProducesResponseType(typeof(PurchaseOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PurchaseOrderResponse>> CancelPurchaseOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }
        return await Run(() => receivingService.CancelPurchaseOrderAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpGet("products/{productId:int}/units")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductUnitOptionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProductUnitOptionResponse>>> GetProductUnits(
        int productId,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.HasAnyWarehouseRole(User))
        {
            return Forbid();
        }
        return await Run(() => receivingService.GetProductUnitsAsync(productId, cancellationToken));
    }

    [HttpGet("warehouses/{warehouseId:int}/bins")]
    [ProducesResponseType(typeof(IReadOnlyList<ReceivingBinOptionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ReceivingBinOptionResponse>>> GetWarehouseBins(
        int warehouseId,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.HasWarehouseRole(User, warehouseId))
        {
            return Forbid();
        }
        return await Run(() => receivingService.GetWarehouseBinsAsync(warehouseId, cancellationToken));
    }

    [HttpGet("receipts")]
    [ProducesResponseType(typeof(IReadOnlyList<GoodsReceiptListItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<GoodsReceiptListItemResponse>>> GetGoodsReceipts(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int? supplierId,
        [FromQuery] int? warehouseId,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        CancellationToken cancellationToken)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 }
            || (!warehouseAuthorization.IsAdmin(User)
                && !warehouseAuthorization.HasAnyWarehouseRole(
                    User,
                    WarehouseAssignmentRoles.Manager,
                    WarehouseAssignmentRoles.Staff)))
        {
            return Forbid();
        }
        return await Run(() => receivingService.GetGoodsReceiptsAsync(
            search,
            status,
            supplierId,
            warehouseId,
            fromDate,
            toDate,
            cancellationToken,
            warehouseScope));
    }

    [HttpGet("receipts/{id:long}")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> GetGoodsReceipt(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        return await Run(() => receivingService.GetGoodsReceiptAsync(id, cancellationToken));
    }

    [HttpPost("receipts")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GoodsReceiptResponse>> CreateGoodsReceipt(
        [FromBody] CreateGoodsReceiptRequest request,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.HasWarehouseRole(
                User,
                request.WarehouseId,
                WarehouseAssignmentRoles.Staff))
        {
            return Forbid();
        }
        try
        {
            var response = await receivingService.CreateGoodsReceiptAsync(
                request with { ReceivedByEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
                cancellationToken,
                AuditActor.FromClaimsPrincipal(User));
            return CreatedAtAction(nameof(GetGoodsReceipt), new { id = response.GoodsReceiptId }, response);
        }
        catch (ReceivingOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPut("receipts/{id:long}/check-in")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> SaveCheckIn(
        long id,
        [FromBody] GoodsReceiptCheckInRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        return await Run(() => receivingService.SaveCheckInAsync(
            id,
            request,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("receipts/{id:long}/submit")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> SubmitGoodsReceipt(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        return await Run(() => receivingService.SubmitGoodsReceiptAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPut("receipts/{id:long}/quality-inspection")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> SaveQualityInspection(
        long id,
        [FromBody] SaveQualityInspectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.QualityControl))
        {
            return NotFound();
        }
        return await Run(() => receivingService.SaveQualityInspectionAsync(
            id,
            request with { InspectorEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("receipts/{id:long}/confirm")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> ConfirmGoodsReceipt(
        long id,
        [FromBody] ConfirmGoodsReceiptRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager))
        {
            return NotFound();
        }
        return await Run(() => receivingService.ConfirmGoodsReceiptAsync(
            id,
            request,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("receipts/{id:long}/reject")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> ReturnGoodsReceipt(
        long id,
        [FromBody] RejectGoodsReceiptRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager))
        {
            return NotFound();
        }
        return await Run(() => receivingService.ReturnGoodsReceiptAsync(
            id,
            request.Reason,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("receipts/{id:long}/cancel")]
    [ProducesResponseType(typeof(GoodsReceiptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GoodsReceiptResponse>> CancelGoodsReceipt(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessReceiptAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager))
        {
            return NotFound();
        }
        return await Run(() => receivingService.CancelGoodsReceiptAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (ReceivingOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    private ObjectResult ToProblem(ReceivingOperationException exception)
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
