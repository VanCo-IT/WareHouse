namespace CommercialWms.Api.Entities;

public sealed class StockTransferDetail
{
    public long TransferDetailId { get; set; }
    public long TransferId { get; set; }
    public long? WmsRequestId { get; set; }
    public long WmsRequestIdKey { get; set; }
    public long? WmsRequestLineId { get; set; }
    public int? UnitId { get; set; }
    public string LineageKind { get; set; } = StockTransferLineageKinds.Request;
    public int ProductId { get; set; }
    public long LotId { get; set; }
    public int SourceBinId { get; set; }
    public int DestinationBinId { get; set; }
    public decimal RequestedQuantity { get; set; }
    public decimal? ShippedQuantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal? QcAcceptedQuantity { get; set; }
    public decimal? QcRejectedQuantity { get; set; }
}
