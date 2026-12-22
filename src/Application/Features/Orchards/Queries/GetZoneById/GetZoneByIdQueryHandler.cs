using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetZoneById;

internal sealed class GetZoneByIdQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetZoneByIdQuery, Result<ZoneResponse>>
{
    public async Task<Result<ZoneResponse>> Handle(
        GetZoneByIdQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<ZoneResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zone = await orchardQueries.GetZoneByIdAsync(request.OrchardId, request.ZoneId, currentUser.Id, ct);
        if (zone is null)
        {
            return Result.Failure<ZoneResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        return Result.Success(zone);
    }
}
