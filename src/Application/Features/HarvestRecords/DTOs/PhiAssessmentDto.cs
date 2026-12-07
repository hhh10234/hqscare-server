using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestRecords.DTOs;

public sealed record PhiAssessmentDto(
    PhiAssessmentStatus Status,
    IReadOnlyList<PhiReasonCode> ReasonCodes,
    DateOnly? HarvestDate,
    DateOnly? EarliestSafeHarvestDate,
    IReadOnlyList<PhiApplicationDto> Applications,
    bool PermitsDelivery,
    bool PermitsAcceptance);

public sealed record PhiApplicationDto(
    Guid? EvidenceId,
    int? EvidenceVersion,
    Guid? CareTaskId,
    Guid? TaskResourceId,
    Guid? InputProductId,
    string? SourceReference,
    DateOnly? ActualApplicationDate,
    int? PreHarvestIntervalDays,
    int? ReEntryIntervalHours,
    DateOnly? EarliestSafeHarvestDate,
    PhiVerifiedLabelBasisDto? LabelBasis);

public sealed record PhiVerifiedLabelBasisDto(
    Guid EvidenceId,
    Guid RevisionId,
    int Version,
    Guid InputProductId,
    Guid VarietyId,
    string RegistrationCode,
    string RegistrationVersion,
    string SourceReference,
    string ApplicationUse,
    string ApplicationMethod,
    decimal MinimumDose,
    decimal MaximumDose,
    string DoseUnit,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveThrough,
    int PreHarvestIntervalDays,
    int? ReEntryIntervalHours);
