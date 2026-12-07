namespace CommercialWms.Api.Contracts.ExternalDispatch;

public sealed record CreateExternalDispatchRequest(
    int WarehouseId,
    string RecipientName,
    string RecipientAddress,
    string Reason,
    IReadOnlyList<CreateExternalDispatchLineRequest> Lines);

public sealed record CreateExternalDispatchLineRequest(
    int ProductId,
    int UnitId,
    long LotId,
    int BinId,
    decimal PlannedQuantity);

public sealed record ExternalDispatchListItemResponse(
    long ExternalDispatchId,
    string DispatchNumber,
    int WarehouseId,
    string WarehouseCode,
    string RecipientName,
    string Status,
    DateTime CreatedAt,
    int LineCount);

public sealed record ExternalDispatchResponse(
    long ExternalDispatchId,
    string DispatchNumber,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string RecipientName,
    string RecipientAddress,
    string Reason,
    string Status,
    DateTime CreatedAt,
    int? CreatedByEmployeeId,
    DateTime? ApprovedAt,
    int? ApprovedByEmployeeId,
    DateTime? ShippedAt,
    int? ShippedByEmployeeId,
    DateTime? DeliveredAt,
    int? DeliveredByEmployeeId,
    IReadOnlyList<ExternalDispatchLineResponse> Lines,
    IReadOnlyList<ExternalDispatchQualityInspectionResponse> InspectionHistory);

public sealed record ExternalDispatchLineResponse(
    long ExternalDispatchDetailId,
    int ProductId,
    string SKU,
    string ProductName,
    int UnitId,
    string UnitCode,
    long LotId,
    string LotCode,
    int BinId,
    string BinCode,
    decimal PlannedQuantity,
    decimal? QcPassedQuantity,
    decimal? ActualShippedQuantity);

public sealed record ShipExternalDispatchRequest(
    IReadOnlyList<ShipExternalDispatchLineRequest> Lines);

public sealed record ShipExternalDispatchLineRequest(
    long ExternalDispatchDetailId,
    decimal ActualShippedQuantity);

public sealed record ExternalDispatchQualityInspectionResponse(
    long ExternalDispatchQualityInspectionId,
    string InspectionNumber,
    DateTime InspectedAt,
    int? InspectorEmployeeId,
    string Result,
    string? Note,
    IReadOnlyList<ExternalDispatchQualityCheckResponse> Checks);

public sealed record ExternalDispatchQualityCheckResponse(
    long ExternalDispatchQualityInspectionDetailId,
    long ExternalDispatchDetailId,
    string CheckName,
    string Result,
    decimal? QcPassedQuantity,
    string? Note);

public sealed record SaveExternalDispatchQualityInspectionRequest(
    int? InspectorEmployeeId,
    string? Note,
    IReadOnlyList<SaveExternalDispatchQualityCheckRequest> Checks);

public sealed record SaveExternalDispatchQualityCheckRequest(
    long ExternalDispatchDetailId,
    string CheckName,
    string Result,
    decimal QcPassedQuantity,
    string? Note);
