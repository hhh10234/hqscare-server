using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;

internal sealed class GetOrchardBoundaryQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardBoundaryQuery, Result<BoundaryDto>>
{
    public async Task<Result<BoundaryDto>> Handle(
        GetOrchardBoundaryQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<BoundaryDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var boundary = await orchardQueries.GetBoundaryAsync(request.OrchardId, currentUser.Id, ct);
        if (boundary is null)
        {
            return Result.Failure<BoundaryDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        return Result.Success(boundary);
    }
}
