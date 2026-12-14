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
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);

    Task<OutboundOrderResponse> ApproveOrderAsync(
        long id,
        int? approvedByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);

    Task<OutboundOrderResponse> ConfirmOrderAsync(
        long id,
        ConfirmOutboundOrderRequest request,
        CancellationToken cancellationToken,
        int? allocatedByEmployeeId = null,
        AuditActor? auditActor = null);

    Task<OutboundOrderResponse> CancelOrderAsync(
        long id,
        CancellationToken cancellationToken,
        int? cancelledByEmployeeId = null,
        AuditActor? auditActor = null);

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
        int? preparedByEmployeeId = null,
        AuditActor? auditActor = null);

    Task<OutboundDeliveryResponse> SaveDeliveryQualityInspectionAsync(
        long id,
        SaveOutboundDeliveryQualityInspectionRequest request,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);

    Task<OutboundDeliveryResponse> ShipDeliveryAsync(
        long id,
        ShipOutboundDeliveryRequest request,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);

    Task<OutboundDeliveryResponse> MarkDeliveredAsync(
        long id,
        CancellationToken cancellationToken,
        int? deliveredByEmployeeId = null,
        AuditActor? auditActor = null);

    Task<OutboundDeliveryResponse> CancelDeliveryAsync(
        long id,
        CancellationToken cancellationToken,
        int? cancelledByEmployeeId = null,
        AuditActor? auditActor = null);
}
