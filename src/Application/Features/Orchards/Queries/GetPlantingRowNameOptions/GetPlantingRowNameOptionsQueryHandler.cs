using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetPlantingRowNameOptions;

internal sealed class GetPlantingRowNameOptionsQueryHandler(IOrchardQueries orchardQueries, ICurrentUser currentUser)
    : IRequestHandler<GetPlantingRowNameOptionsQuery, Result<PaginatedList<PlantingRowNameOptionResponse>>>
{
    public async Task<Result<PaginatedList<PlantingRowNameOptionResponse>>> Handle(GetPlantingRowNameOptionsQuery request, CancellationToken ct)
    {
        var ownerId = currentUser.Id;
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, ownerId, ct))
        {
            return Result.Failure<PaginatedList<PlantingRowNameOptionResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (!await orchardQueries.ZoneBelongsToOrchardAsync(request.OrchardId, request.ZoneId, ct))
        {
            return Result.Failure<PaginatedList<PlantingRowNameOptionResponse>>(ZoneErrors.NotFound(request.ZoneId));
        }

        var searchTerm = string.IsNullOrWhiteSpace(request.SearchTerm) ? null : request.SearchTerm.Trim();
        var options = await orchardQueries.GetPlantingRowNameOptionsAsync(
            request.OrchardId, request.ZoneId, ownerId, searchTerm, request.PageNumber, request.PageSize, ct);
        return Result.Success(options);
    }
}
