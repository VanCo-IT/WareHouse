namespace CommercialWms.Api.Entities;

public sealed class ExternalDispatchQualityInspectionDetail
{
    public long ExternalDispatchQualityInspectionDetailId { get; set; }
    public long ExternalDispatchQualityInspectionId { get; set; }
    public long ExternalDispatchDetailId { get; set; }
    public string CheckName { get; set; } = null!;
    public string Result { get; set; } = null!;
    public decimal? QcPassedQuantity { get; set; }
    public string? Note { get; set; }
}
