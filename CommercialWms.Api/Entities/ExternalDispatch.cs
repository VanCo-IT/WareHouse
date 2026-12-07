namespace CommercialWms.Api.Entities;

public sealed class ExternalDispatch
{
    public long ExternalDispatchId { get; set; }
    public string DispatchNumber { get; set; } = null!;
    public int WarehouseId { get; set; }
    public string RecipientName { get; set; } = null!;
    public string RecipientAddress { get; set; } = null!;
    public string Reason { get; set; } = null!;
    public string Status { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public int? CreatedByEmployeeId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByEmployeeId { get; set; }
    public DateTime? ShippedAt { get; set; }
    public int? ShippedByEmployeeId { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public int? DeliveredByEmployeeId { get; set; }
}
