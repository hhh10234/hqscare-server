using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;

internal sealed class GetPlantingRowsQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetPlantingRowsQuery, Result<PaginatedList<PlantingRowResponse>>>
{
    public async Task<Result<PaginatedList<PlantingRowResponse>>> Handle(
        GetPlantingRowsQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<PaginatedList<PlantingRowResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zoneBelongsToOrchard = await orchardQueries.ZoneBelongsToOrchardAsync(request.OrchardId, request.ZoneId, ct);
        if (!zoneBelongsToOrchard)
        {
            return Result.Failure<PaginatedList<PlantingRowResponse>>(ZoneErrors.NotFound(request.ZoneId));
        }

        var result = await orchardQueries.GetPlantingRowsPagedAsync(
            request.OrchardId,
            request.ZoneId,
            currentUser.Id,
            request.PageNumber,
            request.PageSize,
            ct);

        return Result.Success(result);
    }
}
