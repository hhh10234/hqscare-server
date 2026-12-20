using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;

internal sealed class GetOrchardBoundaryQueryHandler(
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardBoundaryQuery, Result<BoundaryResponse>>
{
    public async Task<Result<BoundaryResponse>> Handle(
        GetOrchardBoundaryQuery request,
        CancellationToken ct)
    {
        var belongsToOwner = await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct);
        if (!belongsToOwner)
        {
            return Result.Failure<BoundaryResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var boundary = await orchardQueries.GetBoundaryAsync(request.OrchardId, currentUser.Id, ct);
        if (boundary is null)
        {
            return Result.Failure<BoundaryResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        return Result.Success(boundary);
    }
}
