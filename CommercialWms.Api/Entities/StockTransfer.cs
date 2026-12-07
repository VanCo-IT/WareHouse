namespace CommercialWms.Api.Entities;

public sealed class StockTransfer
{
    public long TransferId { get; set; }
    public string TransferNumber { get; set; } = null!;
    public long? WmsRequestId { get; set; }
    public long WmsRequestIdKey { get; set; }
    public string LineageKind { get; set; } = StockTransferLineageKinds.Request;
    public int SourceWarehouseId { get; set; }
    public int DestinationWarehouseId { get; set; }
    public DateTime RequestedAt { get; set; }
    public string Status { get; set; } = null!;
    public int? RequestedByEmployeeId { get; set; }
    public string? Note { get; set; }
}

public static class StockTransferLineageKinds
{
    public const string Legacy = "Legacy";
    public const string Request = "Request";
}
