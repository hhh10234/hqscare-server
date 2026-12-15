using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;

internal sealed class CreatePlantingRowCommandHandler(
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
    : IRequestHandler<CreatePlantingRowCommand, Result<PlantingRowResponse>>
{
    public Task<Result<PlantingRowResponse>> Handle(CreatePlantingRowCommand request, CancellationToken ct) =>
        PlantingRowCreationHelper.CreateAsync(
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
}
