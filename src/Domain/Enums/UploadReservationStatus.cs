namespace HQSCare.Domain.Enums;

/// <summary>
/// Lifecycle state of a care task photo upload reservation lease (SPEC §6).
/// </summary>
public enum UploadReservationStatus
{
    Reserved = 0,
    Uploaded = 1,
    Committed = 2,
    Referenced = 3,
    Expired = 4,
    Purged = 5,
    Cancelled = 6
}
