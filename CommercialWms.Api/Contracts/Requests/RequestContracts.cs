using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Requests;

public sealed record RequestLineCreateRequest
{
    [Range(1, long.MaxValue)]
    public long? OriginalRequestLineId { get; init; }

    [Range(1, int.MaxValue)]
    public int ProductId { get; init; }

    [Range(1, int.MaxValue)]
    public int UnitId { get; init; }

    [Range(typeof(decimal), "0.001", "999999999999999.999")]
    public decimal Quantity { get; init; }

    [StringLength(250)]
    public string? Notes { get; init; }
}

public sealed record RequestCreateRequest
{
    [Required, StringLength(20)]
    public string RequestType { get; init; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int? RequesterWarehouseId { get; init; }

    [Range(1, int.MaxValue)]
    public int? SourceWarehouseId { get; init; }

    [Range(1, int.MaxValue)]
    public int? DestinationWarehouseId { get; init; }

    [Range(1, long.MaxValue)]
    public long? OriginalRequestId { get; init; }

    [Required, StringLength(500, MinimumLength = 1)]
    public string Reason { get; init; } = string.Empty;

    [Required, MinLength(1)]
    public IReadOnlyList<RequestLineCreateRequest> Lines { get; init; } = [];
}

public sealed record RequestListItemResponse(
    long RequestId,
    string RequestNumber,
    string RequestType,
    string Status,
    string Reason,
    int? RequesterWarehouseId,
    string? RequesterWarehouseCode,
    int? SourceWarehouseId,
    string? SourceWarehouseCode,
    int? DestinationWarehouseId,
    string? DestinationWarehouseCode,
    string RequesterUserName,
    int LineCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    long? OriginalRequestId);

public sealed record RequestLineResponse(
    long RequestLineId,
    int ProductId,
    string SKU,
    string ProductName,
    int UnitId,
    string UnitCode,
    string UnitName,
    decimal Quantity,
    string? Notes,
    long? OriginalRequestLineId);

public sealed record RequestHistoryResponse(
    long RequestHistoryId,
    string? UserName,
    string ActionName,
    string? FromStatus,
    string? ToStatus,
    string? Comment,
    DateTime CreatedAt,
    int? WarehouseId,
    int? SourceAssignmentVersion);

public sealed record StockTransferDetailCreateRequest
{
    [Range(1, long.MaxValue)]
    public long RequestLineId { get; init; }

    [Range(1, long.MaxValue)]
    public long LotId { get; init; }

    [Range(1, int.MaxValue)]
    public int SourceBinId { get; init; }

    [Range(1, int.MaxValue)]
    public int DestinationBinId { get; init; }

    [Range(typeof(decimal), "0.001", "999999999999999.999")]
    public decimal Quantity { get; init; }
}

public sealed record StockTransferCreateRequest
{
    [Required, MinLength(1)]
    public IReadOnlyList<StockTransferDetailCreateRequest> Details { get; init; } = [];
}

public sealed record StockTransferResponse(
    long TransferId,
    string TransferNumber,
    long RequestId,
    string Status,
    int DetailCount);

public sealed record RequestDetailResponse(
    RequestListItemResponse Request,
    IReadOnlyList<RequestLineResponse> Lines,
    IReadOnlyList<RequestHistoryResponse> History);

public sealed record RequestDecisionRequest
{
    [StringLength(500)]
    public string? Comment { get; init; }
}

public sealed record RequestRejectionRequest
{
    [Required, StringLength(500, MinimumLength = 1)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record RequestApprovalRequest
{
    [Range(1, int.MaxValue)]
    public int? SourceWarehouseId { get; init; }

    [StringLength(500)]
    public string? Comment { get; init; }
}

public sealed record RequestTransferSourceUpdateRequest
{
    [Range(1, int.MaxValue)]
    public int SourceWarehouseId { get; init; }

    [Required, StringLength(500, MinimumLength = 1)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record RequestTransferResponseRequest
{
    public bool Accept { get; init; }

    [StringLength(500)]
    public string? Reason { get; init; }
}
