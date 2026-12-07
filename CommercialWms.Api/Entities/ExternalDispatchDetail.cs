namespace CommercialWms.Api.Entities;

public sealed class ExternalDispatchDetail
{
    public long ExternalDispatchDetailId { get; set; }
    public long ExternalDispatchId { get; set; }
    public int ProductId { get; set; }
    public int UnitId { get; set; }
    public long LotId { get; set; }
    public int BinId { get; set; }
    public decimal PlannedQuantity { get; set; }
    public decimal? QcPassedQuantity { get; set; }
    public decimal? ActualShippedQuantity { get; set; }
}
