namespace HQSCare.Application.Features.HarvestRecords.Contracts;

public sealed record HarvestGradeQuantityRequest(Guid? HarvestGradeId, decimal? QuantityKg);

public sealed record RecordHarvestRequest(
    DateOnly? HarvestDate,
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg,
    IReadOnlyList<HarvestGradeQuantityRequest?>? GradeQuantities);

public sealed record CorrectHarvestRecordRequest(
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg,
    IReadOnlyList<HarvestGradeQuantityRequest?>? GradeQuantities,
    string? CorrectionReason,
    byte[]? RowVersion);
