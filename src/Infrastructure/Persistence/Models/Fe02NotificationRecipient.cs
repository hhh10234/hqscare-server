namespace HQSCare.Infrastructure.Persistence.Models;

internal enum Fe02NotificationRecipientStatus { Pending, Delivered, Skipped }

internal sealed class Fe02NotificationRecipient
{
    public Guid EventId { get; set; }
    public Guid RecipientId { get; set; }
    public Fe02NotificationRecipientStatus Status { get; set; }
    public Guid? NotificationId { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
}
