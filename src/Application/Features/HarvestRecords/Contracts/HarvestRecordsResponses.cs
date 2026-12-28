using HQSCare.Application.Features.HarvestRecords.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestRecords.Contracts;

public sealed record HarvestRecordResponse(
    Guid Id,
    Guid CropSeasonId,
    Guid ZoneId,
    DateOnly HarvestDate,
    Guid MeasurementUnitId,
    string MeasurementUnitCode,
    string MeasurementUnitName,
    decimal EnteredQuantity,
    decimal TotalHarvestedQuantityKg,
    decimal? EstimatedDiscardedQuantityKg,
    decimal GradedQuantityKg,
    string? CorrectionReason,
    bool IsCorrected,
    byte[] RowVersion,
    IReadOnlyList<HarvestRecordGradeQuantityResponse> GradeQuantities)
{
    // AMENDMENT-v0.6 §5: kilograms used by non-cancelled delivery lots in any contract, and what is left for new lots.
    public decimal DeliveredQuantityKg { get; init; }
    public decimal RemainingQuantityKg => Math.Max(TotalHarvestedQuantityKg - DeliveredQuantityKg, 0m);

    public PhiAssessmentResponse PhiAssessment { get; init; } = PhiAssessmentPresentation.Unavailable;
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}

public sealed record HarvestRecordGradeQuantityResponse(
    Guid HarvestGradeId,
    string GradeName,
    int GradeOrder,
    HarvestGradeStatus GradeStatus,
    decimal QuantityKg);

public sealed record PhiAssessmentResponse(
    PhiAssessmentStatus Status,
    IReadOnlyList<PhiReasonCode> ReasonCodes,
    DateOnly? HarvestDate,
    DateOnly? EarliestSafeHarvestDate,
    IReadOnlyList<PhiApplicationResponse> Applications,
    bool PermitsDelivery,
    bool PermitsAcceptance)
{
    public bool HasActiveSafetyHold { get; init; }
}

public sealed record PhiApplicationResponse(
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
    PhiVerifiedLabelBasisResponse? LabelBasis);

public sealed record PhiVerifiedLabelBasisResponse(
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

public sealed record RecordHarvestResponse(Guid Id, PhiAssessmentResponse PhiAssessment)
{
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}
