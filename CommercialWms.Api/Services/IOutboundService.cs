using CommercialWms.Api.Contracts.Outbound;

namespace CommercialWms.Api.Services;

public interface IOutboundService
{
    Task<OutboundOptionsResponse> GetOptionsAsync(
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null);

    Task<IReadOnlyList<OutboundAvailableStockResponse>> GetAvailableStockAsync(
        int warehouseId,
        int productId,
        int unitId,
        CancellationToken cancellationToken);

    Task<OutboundPageResponse<OutboundOrderListItemResponse>> GetOrdersAsync(
        string? search,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null,
        int? createdByEmployeeId = null);

    Task<OutboundOrderResponse> GetOrderAsync(long id, CancellationToken cancellationToken);

    Task<OutboundOrderResponse> CreateOrderAsync(
        CreateOutboundOrderRequest request,
        CancellationToken cancellationToken);

    Task<OutboundOrderResponse> ApproveOrderAsync(
        long id,
        int? approvedByEmployeeId,
        CancellationToken cancellationToken);

    Task<OutboundOrderResponse> ConfirmOrderAsync(
        long id,
        ConfirmOutboundOrderRequest request,
        CancellationToken cancellationToken,
        int? allocatedByEmployeeId = null);

    Task<OutboundOrderResponse> CancelOrderAsync(long id, CancellationToken cancellationToken);

    Task<OutboundPageResponse<OutboundDeliveryListItemResponse>> GetDeliveriesAsync(
        string? search,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null);

    Task<OutboundDeliveryResponse> GetDeliveryAsync(long id, CancellationToken cancellationToken);

    Task<OutboundDeliveryResponse> PrepareDeliveryAsync(
        long id,
        CancellationToken cancellationToken,
        int? preparedByEmployeeId = null);

    Task<OutboundDeliveryResponse> SaveDeliveryQualityInspectionAsync(
        long id,
        SaveOutboundDeliveryQualityInspectionRequest request,
        CancellationToken cancellationToken);

    Task<OutboundDeliveryResponse> ShipDeliveryAsync(
        long id,
        ShipOutboundDeliveryRequest request,
        CancellationToken cancellationToken);

    Task<OutboundDeliveryResponse> MarkDeliveredAsync(
        long id,
        CancellationToken cancellationToken,
        int? deliveredByEmployeeId = null);

    Task<OutboundDeliveryResponse> CancelDeliveryAsync(
        long id,
        CancellationToken cancellationToken,
        int? cancelledByEmployeeId = null);
}
