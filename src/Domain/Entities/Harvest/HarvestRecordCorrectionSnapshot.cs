namespace HQSCare.Domain.Entities;

public sealed record HarvestRecordCorrectionSnapshot(
    Guid HarvestRecordId,
    string CorrectionReason,
    HarvestRecordScalarSnapshot OldScalars,
    HarvestRecordScalarSnapshot NewScalars);

public sealed record HarvestRecordScalarSnapshot(
    Guid MeasurementUnitId,
    decimal EnteredQuantity,
    decimal TotalHarvestedQuantity,
    decimal? EstimatedDiscardedQuantity);
