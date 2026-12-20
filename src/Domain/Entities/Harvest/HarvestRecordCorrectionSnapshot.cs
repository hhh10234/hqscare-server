namespace HQSCare.Domain.Entities;

public sealed record HarvestRecordCorrectionSnapshot(
    Guid HarvestRecordId,
    string CorrectionReason,
    HarvestRecordScalarSnapshot OldScalars,
    HarvestRecordScalarSnapshot NewScalars,
    IReadOnlyList<HarvestGradeQuantitySnapshot> AddedGrades,
    IReadOnlyList<HarvestGradeQuantitySnapshot> ModifiedGrades,
    IReadOnlyList<HarvestGradeQuantitySnapshot> RemovedGrades);

public sealed record HarvestRecordScalarSnapshot(
    Guid MeasurementUnitId,
    decimal EnteredQuantity,
    decimal TotalHarvestedQuantity,
    decimal? EstimatedDiscardedQuantity);

public sealed record HarvestGradeQuantitySnapshot(
    Guid HarvestGradeId,
    decimal OldQuantity,
    decimal NewQuantity);
