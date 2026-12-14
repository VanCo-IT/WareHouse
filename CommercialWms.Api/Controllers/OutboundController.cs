using CommercialWms.Api.Contracts.Outbound;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/outbound")]
public sealed class OutboundController(
    IOutboundService outboundService,
    WarehouseScopeAuthorizationService warehouseAuthorization) : ControllerBase
{
    [HttpGet("options")]
    [ProducesResponseType(typeof(OutboundOptionsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<OutboundOptionsResponse>> GetOptions(CancellationToken cancellationToken)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 })
        {
            return Forbid();
        }

        return await Run(() => outboundService.GetOptionsAsync(cancellationToken, warehouseScope));
    }

    [HttpGet("availability")]
    [ProducesResponseType(typeof(IReadOnlyList<OutboundAvailableStockResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<OutboundAvailableStockResponse>>> GetAvailability(
        [FromQuery] int warehouseId,
        [FromQuery] int productId,
        [FromQuery] int unitId,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.HasWarehouseRole(User, warehouseId))
        {
            return Forbid();
        }
        return await Run(() => outboundService.GetAvailableStockAsync(
            warehouseId,
            productId,
            unitId,
            cancellationToken));
    }

    [HttpGet("orders")]
    [ProducesResponseType(typeof(OutboundPageResponse<OutboundOrderListItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OutboundPageResponse<OutboundOrderListItemResponse>>> GetOrders(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 })
        {
            return Forbid();
        }
        return await Run(() => outboundService.GetOrdersAsync(
            search,
            status,
            page,
            pageSize,
            cancellationToken,
            warehouseScope,
            warehouseAuthorization.GetEmployeeId(User)));
    }

    [HttpGet("orders/{id:long}")]
    [ProducesResponseType(typeof(OutboundOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundOrderResponse>> GetOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessOrderAsync(User, id, cancellationToken))
        {
            return NotFound();
        }
        return await Run(() => outboundService.GetOrderAsync(id, cancellationToken));
    }

    [HttpPost("orders")]
    [ProducesResponseType(typeof(OutboundOrderResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OutboundOrderResponse>> CreateOrder(
        [FromBody] CreateOutboundOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.HasAnyWarehouseRole(
                User,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return Forbid();
        }
        try
        {
            var response = await outboundService.CreateOrderAsync(
                request with { CreatedByEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
                cancellationToken,
                AuditActor.FromClaimsPrincipal(User));
            return CreatedAtAction(nameof(GetOrder), new { id = response.SalesOrderId }, response);
        }
        catch (OutboundOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPost("orders/{id:long}/approve")]
    [ProducesResponseType(typeof(OutboundOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundOrderResponse>> ApproveOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }

        return await Run(() => outboundService.ApproveOrderAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("orders/{id:long}/confirm")]
    [ProducesResponseType(typeof(OutboundOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundOrderResponse>> ConfirmOrder(
        long id,
        [FromBody] ConfirmOutboundOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessOrderAsync(User, id, cancellationToken)
            || !warehouseAuthorization.HasWarehouseRole(
                User,
                request.WarehouseId,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        var employeeId = warehouseAuthorization.GetEmployeeId(User);
        return await Run(() => outboundService.ConfirmOrderAsync(
            id,
            request with { AllocatedByEmployeeId = employeeId },
            cancellationToken,
            employeeId,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("orders/{id:long}/cancel")]
    [ProducesResponseType(typeof(OutboundOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundOrderResponse>> CancelOrder(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessOrderAsync(User, id, cancellationToken)
            || !warehouseAuthorization.HasAnyWarehouseRole(User, WarehouseAssignmentRoles.Manager))
        {
            return NotFound();
        }
        return await Run(() => outboundService.CancelOrderAsync(
            id,
            cancellationToken,
            warehouseAuthorization.GetEmployeeId(User),
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpGet("deliveries")]
    [ProducesResponseType(typeof(OutboundPageResponse<OutboundDeliveryListItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OutboundPageResponse<OutboundDeliveryListItemResponse>>> GetDeliveries(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var warehouseScope = warehouseAuthorization.IsAdmin(User)
            ? null
            : warehouseAuthorization.GetWarehouseIds(User);
        if (warehouseScope is { Length: 0 })
        {
            return Forbid();
        }
        return await Run(() => outboundService.GetDeliveriesAsync(
            search,
            status,
            page,
            pageSize,
            cancellationToken,
            warehouseScope));
    }

    [HttpGet("deliveries/{id:long}")]
    [ProducesResponseType(typeof(OutboundDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundDeliveryResponse>> GetDelivery(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessDeliveryAsync(User, id, cancellationToken))
        {
            return NotFound();
        }
        return await Run(() => outboundService.GetDeliveryAsync(id, cancellationToken));
    }

    [HttpPost("deliveries/{id:long}/prepare")]
    [ProducesResponseType(typeof(OutboundDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundDeliveryResponse>> PrepareDelivery(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessDeliveryAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        return await Run(() => outboundService.PrepareDeliveryAsync(
            id,
            cancellationToken,
            warehouseAuthorization.GetEmployeeId(User),
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPut("deliveries/{id:long}/quality-inspection")]
    [ProducesResponseType(typeof(OutboundDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundDeliveryResponse>> SaveDeliveryQualityInspection(
        long id,
        [FromBody] SaveOutboundDeliveryQualityInspectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessDeliveryAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.QualityControl))
        {
            return NotFound();
        }

        return await Run(() => outboundService.SaveDeliveryQualityInspectionAsync(
            id,
            request with { InspectorEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("deliveries/{id:long}/ship")]
    [ProducesResponseType(typeof(OutboundDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundDeliveryResponse>> ShipDelivery(
        long id,
        [FromBody] ShipOutboundDeliveryRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessDeliveryAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        return await Run(() => outboundService.ShipDeliveryAsync(
            id,
            request with { ShippedByEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
            cancellationToken,
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("deliveries/{id:long}/delivered")]
    [ProducesResponseType(typeof(OutboundDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundDeliveryResponse>> MarkDelivered(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessDeliveryAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }
        return await Run(() => outboundService.MarkDeliveredAsync(
            id,
            cancellationToken,
            warehouseAuthorization.GetEmployeeId(User),
            AuditActor.FromClaimsPrincipal(User)));
    }

    [HttpPost("deliveries/{id:long}/cancel")]
    [ProducesResponseType(typeof(OutboundDeliveryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OutboundDeliveryResponse>> CancelDelivery(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessDeliveryAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager))
        {
            return NotFound();
        }
        return await Run(() => outboundService.CancelDeliveryAsync(
            id,
            cancellationToken,
            warehouseAuthorization.GetEmployeeId(User),
            AuditActor.FromClaimsPrincipal(User)));
    }

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (OutboundOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    private ObjectResult ToProblem(OutboundOperationException exception)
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
