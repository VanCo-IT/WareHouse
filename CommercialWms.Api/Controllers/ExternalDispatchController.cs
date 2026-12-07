using CommercialWms.Api.Contracts.ExternalDispatch;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/external-dispatches")]
public sealed class ExternalDispatchController(
    IExternalDispatchService externalDispatchService,
    WarehouseScopeAuthorizationService warehouseAuthorization) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ExternalDispatchListItemResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExternalDispatchListItemResponse>>> GetDispatches(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var scope = GetWarehouseScope();
        if (scope is { Length: 0 })
        {
            return Forbid();
        }

        return await Run(() => externalDispatchService.GetDispatchesAsync(status, cancellationToken, scope));
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExternalDispatchResponse>> GetDispatch(
        long id,
        CancellationToken cancellationToken)
    {
        var scope = GetWarehouseScope();
        if (scope is { Length: 0 })
        {
            return Forbid();
        }

        return await Run(() => externalDispatchService.GetDispatchAsync(id, cancellationToken, scope));
    }

    [HttpPost]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ExternalDispatchResponse>> CreateDispatch(
        [FromBody] CreateExternalDispatchRequest request,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.HasWarehouseRole(
                User,
                request.WarehouseId,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return Forbid();
        }

        try
        {
            var response = await externalDispatchService.CreateDispatchAsync(
                request,
                warehouseAuthorization.GetEmployeeId(User),
                cancellationToken);
            return CreatedAtAction(nameof(GetDispatch), new { id = response.ExternalDispatchId }, response);
        }
        catch (ExternalDispatchOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPost("{id:long}/approve")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExternalDispatchResponse>> ApproveDispatch(
        long id,
        CancellationToken cancellationToken)
    {
        if (!warehouseAuthorization.IsAdmin(User))
        {
            return Forbid();
        }

        return await Run(() => externalDispatchService.ApproveDispatchAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken));
    }

    [HttpPost("{id:long}/pick")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExternalDispatchResponse>> StartPicking(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessExternalDispatchAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }

        return await Run(() => externalDispatchService.StartPickingAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken));
    }

    [HttpPut("{id:long}/quality-inspection")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExternalDispatchResponse>> SaveQualityInspection(
        long id,
        [FromBody] SaveExternalDispatchQualityInspectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessExternalDispatchAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.QualityControl))
        {
            return NotFound();
        }

        return await Run(() => externalDispatchService.SaveQualityInspectionAsync(
            id,
            request with { InspectorEmployeeId = warehouseAuthorization.GetEmployeeId(User) },
            cancellationToken));
    }

    [HttpPost("{id:long}/ship")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExternalDispatchResponse>> ShipDispatch(
        long id,
        [FromBody] ShipExternalDispatchRequest request,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessExternalDispatchAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }

        return await Run(() => externalDispatchService.ShipDispatchAsync(
            id,
            request,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken));
    }

    [HttpPost("{id:long}/delivered")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExternalDispatchResponse>> MarkDelivered(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessExternalDispatchAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager,
                WarehouseAssignmentRoles.Staff))
        {
            return NotFound();
        }

        return await Run(() => externalDispatchService.MarkDeliveredAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken));
    }

    [HttpPost("{id:long}/cancel")]
    [ProducesResponseType(typeof(ExternalDispatchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExternalDispatchResponse>> CancelDispatch(
        long id,
        CancellationToken cancellationToken)
    {
        if (!await warehouseAuthorization.CanAccessExternalDispatchAsync(
                User,
                id,
                cancellationToken,
                WarehouseAssignmentRoles.Manager))
        {
            return NotFound();
        }

        return await Run(() => externalDispatchService.CancelDispatchAsync(
            id,
            warehouseAuthorization.GetEmployeeId(User),
            cancellationToken));
    }

    private int[]? GetWarehouseScope() => warehouseAuthorization.IsAdmin(User)
        ? null
        : warehouseAuthorization.GetWarehouseIds(User);

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (ExternalDispatchOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    private ObjectResult ToProblem(ExternalDispatchOperationException exception) =>
        new(new ProblemDetails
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
