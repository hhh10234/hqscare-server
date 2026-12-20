using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRowByName;

internal sealed class CreatePlantingRowByNameCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
#if NAME_KEY_DROP
    IPlantingRowRepository plantingRowRepository,
#else
    IPlantingRowLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CreatePlantingRowByNameCommand, Result<PlantingRowNameOptionResponse>>
{
    public async Task<Result<PlantingRowNameOptionResponse>> Handle(CreatePlantingRowByNameCommand request, CancellationToken ct)
    {
        var result = await PlantingRowCreationHelper.CreateAsync(
            memberOrchardRepository,
            zoneRepository,
#if NAME_KEY_DROP
            plantingRowRepository,
#else
            legacyCodes,
#endif
            changeHistoryRepository,
            currentUser,
            timeProvider,
            request.OrchardId,
            request.ZoneId,
            request.RowName,
            request.RowLineGeometry,
            ct);
        if (result.IsFailure)
        {
            return Result.Failure<PlantingRowNameOptionResponse>(result.Error);
        }

        var row = result.Value;
        return Result.Success(new PlantingRowNameOptionResponse(row.Id, row.ZoneId, row.RowName, row.RowLineGeometry, () => row.RowVersion));
    }
}
