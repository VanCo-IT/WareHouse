using CommercialWms.Api.Contracts.Receiving;

namespace CommercialWms.Api.Services;

public interface IReceivingService
{
    Task<IReadOnlyList<PurchaseOrderResponse>> GetPurchaseOrdersAsync(string? status, CancellationToken cancellationToken);
    Task<PurchaseOrderResponse> GetPurchaseOrderAsync(long id, CancellationToken cancellationToken);
    Task<PurchaseOrderResponse> CreatePurchaseOrderAsync(
        CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<PurchaseOrderResponse> SubmitPurchaseOrderAsync(
        long id,
        int? submittedByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<PurchaseOrderResponse> ApprovePurchaseOrderAsync(
        long id,
        int? approvedByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<PurchaseOrderResponse> CancelPurchaseOrderAsync(
        long id,
        int? cancelledByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<IReadOnlyList<ProductUnitOptionResponse>> GetProductUnitsAsync(int productId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReceivingBinOptionResponse>> GetWarehouseBinsAsync(int warehouseId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GoodsReceiptListItemResponse>> GetGoodsReceiptsAsync(
        string? search,
        string? status,
        int? supplierId,
        int? warehouseId,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null);
    Task<GoodsReceiptResponse> GetGoodsReceiptAsync(long id, CancellationToken cancellationToken);
    Task<GoodsReceiptResponse> CreateGoodsReceiptAsync(
        CreateGoodsReceiptRequest request,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<GoodsReceiptResponse> SaveCheckInAsync(
        long id,
        GoodsReceiptCheckInRequest request,
        int? checkedInByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<GoodsReceiptResponse> SubmitGoodsReceiptAsync(
        long id,
        int? submittedByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<GoodsReceiptResponse> ReturnGoodsReceiptAsync(
        long id,
        string reason,
        int? returnedByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<GoodsReceiptResponse> SaveQualityInspectionAsync(
        long id,
        SaveQualityInspectionRequest request,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<GoodsReceiptResponse> ConfirmGoodsReceiptAsync(
        long id,
        ConfirmGoodsReceiptRequest request,
        int? confirmedByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
    Task<GoodsReceiptResponse> CancelGoodsReceiptAsync(
        long id,
        int? cancelledByEmployeeId,
        CancellationToken cancellationToken,
        AuditActor? auditActor = null);
}
