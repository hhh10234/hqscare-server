using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class PhiEvidenceDocument : BaseEntity
{
    private PhiEvidenceDocument()
    {
    }

    public Guid CropSeasonId { get; private set; }
    public Guid ZoneId { get; private set; }
    public Guid VarietyId { get; private set; }
    public PhiEvidenceKind Kind { get; private set; }
    public Guid? DeliveryLotId { get; private set; }
    public Guid? InputProductId { get; private set; }
    public Guid? TaskResourceId { get; private set; }
    public int CurrentVersion { get; private set; }
    public PhiEvidenceStatus CurrentStatus { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static PhiEvidenceDocument Create(
        Guid cropSeasonId,
        Guid zoneId,
        Guid varietyId,
        PhiEvidenceKind kind,
        Guid? deliveryLotId,
        Guid? inputProductId,
        Guid? taskResourceId) => new()
    {
        Id = Guid.NewGuid(),
        CropSeasonId = cropSeasonId,
        ZoneId = zoneId,
        VarietyId = varietyId,
        Kind = kind,
        DeliveryLotId = deliveryLotId,
        InputProductId = inputProductId,
        TaskResourceId = taskResourceId
    };

    public PhiEvidenceRevision Submit(PhiEvidenceContent content, Guid actor, DateTimeOffset now)
    {
        CurrentVersion++;
        CurrentStatus = PhiEvidenceStatus.Pending;
        return PhiEvidenceRevision.Create(Id, CurrentVersion, content, actor, now);
    }

    public Result Review(PhiEvidenceRevision revision, bool verify, string reason, Guid actor, DateTimeOffset now)
    {
        if (revision.DocumentId != Id
            || revision.Version != CurrentVersion
            || CurrentStatus != PhiEvidenceStatus.Pending
            || revision.Status != PhiEvidenceStatus.Pending)
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        if (revision.SubmittedBy == actor)
        {
            return Result.Failure(PhiEvidenceErrors.SelfReviewForbidden);
        }

        CurrentStatus = verify ? PhiEvidenceStatus.Verified : PhiEvidenceStatus.Rejected;
        revision.RecordReview(CurrentStatus, reason, actor, now);
        return Result.Success();
    }
}

public sealed record PhiEvidenceContent(
    DateOnly Date,
    DateOnly? EndDate,
    string SourceReference,
    string SourceContent,
    string Reason,
    Guid? LabelEvidenceRevisionId,
    string? RegistrationCode,
    string? RegistrationVersion,
    string? ApplicationUse,
    string? ApplicationMethod,
    decimal? Dose,
    decimal? MinimumDose,
    decimal? MaximumDose,
    string? DoseUnit,
    int? PreHarvestIntervalDays,
    int? ReEntryIntervalHours);
