using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;

public sealed record RecordHarvestCommand(
    Guid CropSeasonId,
    DateOnly? HarvestDate,
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg) : ICommand<Result<RecordHarvestResponse>>, IPhiSeasonMutationCommand;
