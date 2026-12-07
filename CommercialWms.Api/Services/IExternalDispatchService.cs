using CommercialWms.Api.Contracts.ExternalDispatch;

namespace CommercialWms.Api.Services;

public interface IExternalDispatchService
{
    Task<IReadOnlyList<ExternalDispatchListItemResponse>> GetDispatchesAsync(
        string? status,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null);

    Task<ExternalDispatchResponse> GetDispatchAsync(
        long id,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null);

    Task<ExternalDispatchResponse> CreateDispatchAsync(
        CreateExternalDispatchRequest request,
        int? createdByEmployeeId,
        CancellationToken cancellationToken);

    Task<ExternalDispatchResponse> ApproveDispatchAsync(
        long id,
        int? approvedByEmployeeId,
        CancellationToken cancellationToken);

    Task<ExternalDispatchResponse> StartPickingAsync(
        long id,
        int? startedByEmployeeId,
        CancellationToken cancellationToken);

    Task<ExternalDispatchResponse> SaveQualityInspectionAsync(
        long id,
        SaveExternalDispatchQualityInspectionRequest request,
        CancellationToken cancellationToken);

    Task<ExternalDispatchResponse> ShipDispatchAsync(
        long id,
        ShipExternalDispatchRequest request,
        int? shippedByEmployeeId,
        CancellationToken cancellationToken);

    Task<ExternalDispatchResponse> MarkDeliveredAsync(
        long id,
        int? deliveredByEmployeeId,
        CancellationToken cancellationToken);

    Task<ExternalDispatchResponse> CancelDispatchAsync(
        long id,
        int? cancelledByEmployeeId,
        CancellationToken cancellationToken);
}
