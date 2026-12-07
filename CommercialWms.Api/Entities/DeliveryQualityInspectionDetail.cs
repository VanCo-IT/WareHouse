namespace CommercialWms.Api.Entities;

public sealed class DeliveryQualityInspectionDetail
{
    public long DeliveryQualityInspectionDetailId { get; set; }
    public long DeliveryQualityInspectionId { get; set; }
    public long DeliveryDetailId { get; set; }
    public string CheckName { get; set; } = null!;
    public string Result { get; set; } = null!;
    public string? Note { get; set; }
}
