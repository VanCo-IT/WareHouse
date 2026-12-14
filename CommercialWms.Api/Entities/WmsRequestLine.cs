namespace CommercialWms.Api.Entities;

public sealed class WmsRequestLine
{
    public long RequestLineId { get; set; }
    public long RequestId { get; set; }
    public long? OriginalRequestId { get; set; }
    public long OriginalRequestIdKey { get; set; }
    public long? OriginalRequestLineId { get; set; }
    public string LineageKind { get; set; } = WmsRequestLineageKinds.Root;
    public int ProductId { get; set; }
    public int UnitId { get; set; }
    public decimal Quantity { get; set; }
    public decimal? ApprovedQuantity { get; set; }
    public string? Notes { get; set; }
    public WmsRequest? Request { get; set; }
    public WmsRequestLine? OriginalRequestLine { get; set; }
}

public static class WmsRequestLineageKinds
{
    public const string Legacy = "Legacy";
    public const string Root = "Root";
    public const string Request = "Request";
}
