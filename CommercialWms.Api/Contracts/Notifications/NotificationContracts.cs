namespace CommercialWms.Api.Contracts.Notifications;

public sealed record NotificationResponse(
    long NotificationId,
    long? RequestId,
    string Title,
    string Message,
    string Link,
    DateTime CreatedAt,
    DateTime? ReadAt);

public sealed record NotificationSummaryResponse(
    int UnreadCount,
    IReadOnlyList<NotificationResponse> Items);
