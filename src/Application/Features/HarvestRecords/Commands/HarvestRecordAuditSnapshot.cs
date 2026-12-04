using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.HarvestRecords.Commands;

// Shape of the ChangeHistory old/new values, shared so recording and correcting a harvest store the same fields.
internal sealed record HarvestRecordAuditSnapshot(
    DateOnly HarvestDate,
    Guid MeasurementUnitId,
    decimal EnteredQuantity,
    decimal TotalHarvestedQuantity,
    decimal? EstimatedDiscardedQuantity,
    IReadOnlyList<HarvestRecordAuditGradeLine> GradeQuantities)
{
    public const string Fields =
        "HarvestDate,MeasurementUnitId,EnteredQuantity,TotalHarvestedQuantity,EstimatedDiscardedQuantity,GradeQuantities";

    public static HarvestRecordAuditSnapshot Of(HarvestRecord record) => new(
        record.HarvestDate,
        record.MeasurementUnitId,
        record.EnteredQuantity,
        record.TotalHarvestedQuantity,
        record.EstimatedDiscardedQuantity,
        record.GradeQuantities
            .OrderBy(g => g.HarvestGradeId)
            .Select(g => new HarvestRecordAuditGradeLine(g.HarvestGradeId, g.Quantity))
            .ToList());
}

internal sealed record HarvestRecordAuditGradeLine(Guid HarvestGradeId, decimal Quantity);
