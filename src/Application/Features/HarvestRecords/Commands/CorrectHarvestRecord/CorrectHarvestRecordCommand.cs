using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;

namespace HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;

public sealed record CorrectHarvestRecordCommand(
    Guid CropSeasonId,
    Guid HarvestRecordId,
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg,
    IReadOnlyList<HarvestGradeQuantityInput?>? GradeQuantities,
    string? CorrectionReason,
    byte[]? RowVersion) : ICommand, IPhiSeasonMutationCommand;
