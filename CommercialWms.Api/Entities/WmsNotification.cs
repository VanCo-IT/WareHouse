namespace CommercialWms.Api.Entities;

public sealed class WmsNotification
{
    public long NotificationId { get; set; }
    public int UserId { get; set; }
    public long? RequestId { get; set; }
    public string Title { get; set; } = null!;
    public string Message { get; set; } = null!;
    public string Link { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
