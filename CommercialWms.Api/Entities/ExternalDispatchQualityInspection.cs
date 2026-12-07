namespace CommercialWms.Api.Entities;

public sealed class ExternalDispatchQualityInspection
{
    public long ExternalDispatchQualityInspectionId { get; set; }
    public string InspectionNumber { get; set; } = null!;
    public long ExternalDispatchId { get; set; }
    public DateTime InspectedAt { get; set; }
    public int? InspectorEmployeeId { get; set; }
    public string Result { get; set; } = null!;
    public string? Note { get; set; }
}
