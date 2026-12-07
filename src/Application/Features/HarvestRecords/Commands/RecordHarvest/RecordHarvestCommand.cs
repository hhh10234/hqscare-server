using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.HarvestRecords.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;

public sealed record RecordHarvestCommand(
    Guid CropSeasonId,
    DateOnly? HarvestDate,
    Guid? MeasurementUnitId,
    decimal? EnteredQuantity,
    decimal? EstimatedDiscardedQuantityKg,
    IReadOnlyList<HarvestGradeQuantityInput?>? GradeQuantities) : ICommand<Result<RecordHarvestResponseDto>>, IPhiSeasonMutationCommand;

public sealed record HarvestGradeQuantityInput(Guid? HarvestGradeId, decimal? QuantityKg);
