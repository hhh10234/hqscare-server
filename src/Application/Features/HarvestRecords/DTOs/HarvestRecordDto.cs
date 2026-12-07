using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestRecords.DTOs;

public sealed record HarvestRecordDto(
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
    IReadOnlyList<HarvestRecordGradeQuantityDto> GradeQuantities)
{
    public PhiAssessmentDto PhiAssessment { get; init; } = PhiAssessmentPresentation.Unavailable;
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}

public sealed record HarvestRecordGradeQuantityDto(
    Guid HarvestGradeId,
    string GradeName,
    int GradeOrder,
    HarvestGradeStatus GradeStatus,
    decimal QuantityKg);
