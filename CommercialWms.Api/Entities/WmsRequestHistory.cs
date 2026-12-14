namespace CommercialWms.Api.Entities;

public sealed class WmsRequestHistory
{
    public long RequestHistoryId { get; set; }
    public long RequestId { get; set; }
    public int? UserId { get; set; }
    public string ActionName { get; set; } = null!;
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? Comment { get; set; }
    public int? WarehouseId { get; set; }
    public int? SourceAssignmentVersion { get; set; }
    public Guid? OperationId { get; set; }
    public string? OperationPayloadHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public WmsRequest? Request { get; set; }
}
