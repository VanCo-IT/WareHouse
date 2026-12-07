using System.Security.Claims;
using CommercialWms.Api.Contracts.Requests;

namespace CommercialWms.Api.Services;

public interface IRequestsService
{
    Task<IReadOnlyList<RequestListItemResponse>> GetRequestsAsync(
        ClaimsPrincipal actor,
        string? status,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> GetRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> CreateRequestAsync(
        ClaimsPrincipal actor,
        RequestCreateRequest request,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> SubmitRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDecisionRequest request,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> ApproveRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestApprovalRequest request,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> RejectRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestRejectionRequest request,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> RespondToTransferAsync(
        ClaimsPrincipal actor,
        long requestId,
        bool accept,
        string? reason,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> ChangeTransferSourceAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestTransferSourceUpdateRequest request,
        CancellationToken cancellationToken);

    Task<StockTransferResponse> CreateStockTransferAsync(
        ClaimsPrincipal actor,
        long requestId,
        StockTransferCreateRequest request,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> StartRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDecisionRequest request,
        CancellationToken cancellationToken);

    Task<RequestDetailResponse> CancelRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDecisionRequest request,
        CancellationToken cancellationToken);
}

public sealed class RequestOperationException(int statusCode, string title, string detail)
    : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}
