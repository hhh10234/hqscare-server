namespace HQSCare.Infrastructure.Persistence.Models;

internal enum Fe02NotificationEventKind { SupplyRequestPublished, DeliveryRecorded, OutputContractEnded, SupplyRequestChanged, DeliveryChanged, CommitmentChanged, OutputContractAmended }
internal enum Fe02NotificationJobStatus { Pending, Processing, Completed }

internal sealed class Fe02NotificationJob
{
    public Guid EventId { get; set; }
    public Fe02NotificationEventKind EventKind { get; set; }
    public Guid TargetId { get; set; }
    public Guid OriginalActorId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    // Recipient-facing text for SupplyRequestChanged (MSG-81) DeliveryChanged (MSG-89), CommitmentChanged (MSG-84) and OutputContractAmended (UC-088); NULL for the other kinds, whose text is fixed.
    public string? Detail { get; set; }
    public Fe02NotificationJobStatus Status { get; set; }
    public Guid? LeaseOwner { get; set; }
    public long LeaseGeneration { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
