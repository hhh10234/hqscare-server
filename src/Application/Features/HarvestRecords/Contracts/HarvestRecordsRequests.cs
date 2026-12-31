namespace HQSCare.Application.Features.HarvestRecords.Contracts;

public sealed record RecordHarvestRequest(
    DateOnly? HarvestDate,
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg);

public sealed record CorrectHarvestRecordRequest(
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg,
    string? CorrectionReason,
    byte[]? RowVersion);
