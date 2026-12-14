namespace CommercialWms.Api.Entities;

public sealed class WmsRequest
{
    public long RequestId { get; set; }
    public string RequestNumber { get; set; } = null!;
    public string RequestType { get; set; } = null!;
    public string Status { get; set; } = WmsRequestStatuses.Draft;
    public int RequesterUserId { get; set; }
    public int? RequesterEmployeeId { get; set; }
    public int? RequesterWarehouseId { get; set; }
    public int? SourceWarehouseId { get; set; }
    public int? DestinationWarehouseId { get; set; }
    public long? OriginalRequestId { get; set; }
    public long OriginalRequestIdKey { get; set; }
    public int SourceAssignmentVersion { get; set; }
    public string Reason { get; set; } = null!;
    public int? AssignedToUserId { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public DateTime? RejectedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public static class WmsRequestTypes
{
    public const string Inbound = "Inbound";
    public const string Outbound = "Outbound";
    public const string Transfer = "Transfer";
    public const string StockCount = "StockCount";
    public const string Disposal = "Disposal";
    public const string Discrepancy = "Discrepancy";

    public static bool IsValid(string value) =>
        value is Inbound or Outbound or Transfer or StockCount or Disposal or Discrepancy;
}

public static class WmsRequestStatuses
{
    public const string Draft = "Draft";
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string InProgress = "InProgress";
    public const string PartiallyFulfilled = "PartiallyFulfilled";
    public const string Shipped = "Shipped";
    public const string PartiallyReceived = "PartiallyReceived";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";

    public static bool IsValid(string value) =>
        value is Draft or Pending or Approved or Rejected or InProgress
            or PartiallyFulfilled or Shipped or PartiallyReceived or Completed or Cancelled;
}
