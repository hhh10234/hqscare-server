using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowById;

internal sealed class GetPlantingRowByIdQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPlantingRowByIdQuery, Result<PlantingRowDto>>
{
    public async Task<Result<PlantingRowDto>> Handle(
        GetPlantingRowByIdQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<PlantingRowDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zoneBelongsToOrchard = await orchardQueries.ZoneBelongsToOrchardAsync(request.OrchardId, request.ZoneId, ct);
        if (!zoneBelongsToOrchard)
        {
            return Result.Failure<PlantingRowDto>(ZoneErrors.NotFound(request.ZoneId));
        }

        var row = await orchardQueries.GetPlantingRowByIdAsync(
            request.OrchardId,
            request.ZoneId,
            request.RowId,
            currentUser.Id,
            ct);

        if (row is null)
        {
            return Result.Failure<PlantingRowDto>(PlantingRowErrors.NotFound(request.RowId));
        }

        return Result.Success(row);
    }
}
