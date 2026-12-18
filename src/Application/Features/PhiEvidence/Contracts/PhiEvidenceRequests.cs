using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.PhiEvidence.Contracts;

public sealed record PhiEvidenceInput(
    DateOnly? Date,
    DateOnly? EndDate,
    string? SourceReference,
    string? SourceContent,
    string? Reason,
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
    int? ReEntryIntervalHours,
    bool? ReEntryApplies)
{
    internal PhiEvidenceContent ToDomain() => new(
        Date!.Value, EndDate, SourceReference!.Trim(), SourceContent!.Trim(), Reason!.Trim(), LabelEvidenceRevisionId,
        RegistrationCode?.Trim(), RegistrationVersion?.Trim(), ApplicationUse?.Trim(), ApplicationMethod?.Trim(),
        Dose, MinimumDose, MaximumDose, DoseUnit?.Trim(), PreHarvestIntervalDays, ReEntryIntervalHours);
}

public sealed record SubmitPhiEvidenceRequest(
    PhiEvidenceKind Kind,
    Guid? DeliveryLotId,
    Guid? InputProductId,
    Guid? TaskResourceId,
    PhiEvidenceInput? Content);

public sealed record CorrectPhiEvidenceRequest(byte[]? RowVersion, PhiEvidenceInput? Content);

public sealed record ReviewPhiEvidenceRequest(int Version, bool? Verified, string? Reason);
