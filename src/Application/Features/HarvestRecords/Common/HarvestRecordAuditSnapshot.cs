using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.HarvestRecords.Common;

// Shape of the ChangeHistory old/new values, shared so recording and correcting a harvest store the same fields.
internal sealed record HarvestRecordAuditSnapshot(
    DateOnly HarvestDate,
    Guid MeasurementUnitId,
    decimal EnteredQuantity,
    decimal TotalHarvestedQuantity,
    decimal? EstimatedDiscardedQuantity)
{
    public const string Fields =
        "HarvestDate,MeasurementUnitId,EnteredQuantity,TotalHarvestedQuantity,EstimatedDiscardedQuantity";

    public static HarvestRecordAuditSnapshot Of(HarvestRecord record) => new(
        record.HarvestDate,
        record.MeasurementUnitId,
        record.EnteredQuantity,
        record.TotalHarvestedQuantity,
        record.EstimatedDiscardedQuantity);
}
