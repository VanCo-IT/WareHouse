using CommercialWms.Api.Contracts.Requests;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/requests")]
public sealed class RequestsController(IRequestsService requestsService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<RequestListItemResponse>>> GetRequests(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        return await Run(() => requestsService.GetRequestsAsync(User, status, cancellationToken));
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<RequestDetailResponse>> GetRequest(
        long id,
        CancellationToken cancellationToken)
    {
        return await Run(() => requestsService.GetRequestAsync(User, id, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<RequestDetailResponse>> CreateRequest(
        RequestCreateRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await requestsService.CreateRequestAsync(User, request, cancellationToken);
            return CreatedAtAction(nameof(GetRequest), new { id = result.Request.RequestId }, result);
        }
        catch (RequestOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPut("{id:long}")]
    public Task<ActionResult<RequestDetailResponse>> UpdateDraftRequest(
        long id,
        RequestDraftUpdateRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.UpdateDraftRequestAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/submit")]
    public Task<ActionResult<RequestDetailResponse>> SubmitRequest(
        long id,
        RequestDecisionRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.SubmitRequestAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/approve")]
    public Task<ActionResult<RequestDetailResponse>> ApproveRequest(
        long id,
        RequestApprovalRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.ApproveRequestAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/reject")]
    public Task<ActionResult<RequestDetailResponse>> RejectRequest(
        long id,
        RequestRejectionRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.RejectRequestAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/transfer-response")]
    public Task<ActionResult<RequestDetailResponse>> RespondToTransfer(
        long id,
        RequestTransferResponseRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.RespondToTransferAsync(
            User,
            id,
            request.Accept,
            request.Reason,
            cancellationToken));

    [HttpPost("{id:long}/change-source")]
    public Task<ActionResult<RequestDetailResponse>> ChangeTransferSource(
        long id,
        RequestTransferSourceUpdateRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.ChangeTransferSourceAsync(User, id, request, cancellationToken));

    [HttpGet("{id:long}/stock-transfer-allocation-options")]
    public async Task<ActionResult<RequestStockTransferAllocationOptionsResponse>> GetStockTransferAllocationOptions(
        long id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await requestsService.GetStockTransferAllocationOptionsAsync(
                User,
                id,
                cancellationToken));
        }
        catch (RequestOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPost("{id:long}/stock-transfer")]
    public async Task<ActionResult<StockTransferResponse>> CreateStockTransfer(
        long id,
        StockTransferCreateRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await requestsService.CreateStockTransferAsync(User, id, request, cancellationToken);
            return CreatedAtAction(nameof(GetRequest), new { id }, result);
        }
        catch (RequestOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    [HttpPost("{id:long}/ship")]
    public Task<ActionResult<RequestDetailResponse>> ShipStockTransfer(
        long id,
        StockTransferShipmentRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.ShipStockTransferAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/receive")]
    public Task<ActionResult<RequestDetailResponse>> ReceiveStockTransfer(
        long id,
        StockTransferReceiptRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.ReceiveStockTransferAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/quality")]
    public Task<ActionResult<RequestDetailResponse>> RecordStockTransferQuality(
        long id,
        StockTransferQualityRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.RecordStockTransferQualityAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/start")]
    public Task<ActionResult<RequestDetailResponse>> StartRequest(
        long id,
        RequestDecisionRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.StartRequestAsync(User, id, request, cancellationToken));

    [HttpPost("{id:long}/cancel")]
    public Task<ActionResult<RequestDetailResponse>> CancelRequest(
        long id,
        RequestDecisionRequest request,
        CancellationToken cancellationToken) =>
        Run(() => requestsService.CancelRequestAsync(User, id, request, cancellationToken));

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (RequestOperationException exception)
        {
            return ToProblem(exception);
        }
    }

    private ObjectResult ToProblem(RequestOperationException exception) =>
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
