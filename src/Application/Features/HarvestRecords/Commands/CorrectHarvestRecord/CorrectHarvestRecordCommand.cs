using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;

public sealed record CorrectHarvestRecordCommand(
    Guid CropSeasonId,
    Guid HarvestRecordId,
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg,
    string? CorrectionReason,
    byte[]? RowVersion) : ICommand, IPhiSeasonMutationCommand;
