using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetZonesPaged;

internal sealed class GetZonesPagedQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetZonesPagedQuery, Result<PaginatedList<ZoneDto>>>
{
    public async Task<Result<PaginatedList<ZoneDto>>> Handle(
        GetZonesPagedQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<PaginatedList<ZoneDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var result = await orchardQueries.GetZonesPagedAsync(
            request.OrchardId,
            currentUser.Id,
            request.PageNumber,
            request.PageSize,
            ct);

        return Result.Success(result);
    }
}
