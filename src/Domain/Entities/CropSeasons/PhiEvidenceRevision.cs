using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class PhiEvidenceRevision : BaseEntity
{
    private PhiEvidenceRevision()
    {
    }

    public const int MaxSourceReferenceLength = 300;
    public const int MaxSourceContentLength = 8000;
    public const int MaxReasonLength = 500;
    public const int MaxUseLength = 150;
    public const int MaxMethodLength = 150;
    public const int MaxDoseUnitLength = 50;
    public const int MaxRegistrationVersionLength = 100;
    public const int MaxInterval = 3650;
    public const decimal MaxDose = 99999999.9999m;

    public Guid DocumentId { get; private set; }
    public int Version { get; private set; }
    public DateOnly Date { get; private set; }
    public DateOnly? EndDate { get; private set; }
    public string SourceReference { get; private set; } = string.Empty;
    public string SourceContent { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public Guid? LabelEvidenceRevisionId { get; private set; }
    public string? RegistrationCode { get; private set; }
    public string? RegistrationVersion { get; private set; }
    public string? ApplicationUse { get; private set; }
    public string? ApplicationMethod { get; private set; }
    public decimal? Dose { get; private set; }
    public decimal? MinimumDose { get; private set; }
    public decimal? MaximumDose { get; private set; }
    public string? DoseUnit { get; private set; }
    public int? PreHarvestIntervalDays { get; private set; }
    public int? ReEntryIntervalHours { get; private set; }
    public PhiEvidenceStatus Status { get; private set; }
    public Guid SubmittedBy { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewReason { get; private set; }
    public PhiEvidenceDocument? Document { get; private set; }

    internal static PhiEvidenceRevision Create(Guid documentId, int version, PhiEvidenceContent content, Guid actor, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            DocumentId = documentId,
            Version = version,
            Date = content.Date,
            EndDate = content.EndDate,
            SourceReference = content.SourceReference,
            SourceContent = content.SourceContent,
            Reason = content.Reason,
            LabelEvidenceRevisionId = content.LabelEvidenceRevisionId,
            RegistrationCode = content.RegistrationCode,
            RegistrationVersion = content.RegistrationVersion,
            ApplicationUse = content.ApplicationUse,
            ApplicationMethod = content.ApplicationMethod,
            Dose = content.Dose,
            MinimumDose = content.MinimumDose,
            MaximumDose = content.MaximumDose,
            DoseUnit = content.DoseUnit,
            PreHarvestIntervalDays = content.PreHarvestIntervalDays,
            ReEntryIntervalHours = content.ReEntryIntervalHours,
            Status = PhiEvidenceStatus.Pending,
            SubmittedBy = actor,
            SubmittedAt = now
        };

    internal void RecordReview(PhiEvidenceStatus status, string reason, Guid actor, DateTimeOffset now)
    {
        Status = status;
        ReviewReason = reason;
        ReviewedBy = actor;
        ReviewedAt = now;
    }
}
