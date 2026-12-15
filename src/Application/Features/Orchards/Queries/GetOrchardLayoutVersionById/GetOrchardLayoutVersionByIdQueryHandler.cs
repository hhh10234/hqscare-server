using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersionById;

internal sealed class GetOrchardLayoutVersionByIdQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardLayoutVersionByIdQuery, Result<OrchardLayoutVersionDetailResponse>>
{
    public async Task<Result<OrchardLayoutVersionDetailResponse>> Handle(
        GetOrchardLayoutVersionByIdQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<OrchardLayoutVersionDetailResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        return await orchardQueries.GetLayoutVersionDetailByIdAsync(orchard.Id, request.VersionId, ct);
    }
}
