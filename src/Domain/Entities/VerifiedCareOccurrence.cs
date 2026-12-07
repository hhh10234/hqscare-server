using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class VerifiedCareOccurrence : BaseEntity
{
    private VerifiedCareOccurrence()
    {
    }

    internal VerifiedCareOccurrence(ExpectedCare care) : base(Guid.NewGuid())
    {
        ExpectedCareId = care.Id;
        OccurrenceNumber = care.OccurrenceNumber;
        ExpectedDate = care.ExpectedDate;
        DueDate = care.DueWindowEnd;
        VerifiedCareTaskId = care.VerifiedCareTaskId;
    }

    public Guid ExpectedCareId { get; private set; }

    public int OccurrenceNumber { get; private set; }

    public DateOnly ExpectedDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    public Guid? VerifiedCareTaskId { get; private set; }

    public ExpectedCare? ExpectedCare { get; private set; }
}
