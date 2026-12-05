using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetZoneNameOptions;

internal sealed class GetZoneNameOptionsQueryHandler(IOrchardQueries orchardQueries, ICurrentUser currentUser)
    : IRequestHandler<GetZoneNameOptionsQuery, Result<PaginatedList<ZoneNameOptionDto>>>
{
    public async Task<Result<PaginatedList<ZoneNameOptionDto>>> Handle(GetZoneNameOptionsQuery request, CancellationToken ct)
    {
        var ownerId = currentUser.Id;
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, ownerId, ct))
        {
            return Result.Failure<PaginatedList<ZoneNameOptionDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var searchTerm = string.IsNullOrWhiteSpace(request.SearchTerm) ? null : request.SearchTerm.Trim();
        var options = await orchardQueries.GetZoneNameOptionsAsync(request.OrchardId, ownerId, searchTerm, request.PageNumber, request.PageSize, ct);
        return Result.Success(options);
    }
}
