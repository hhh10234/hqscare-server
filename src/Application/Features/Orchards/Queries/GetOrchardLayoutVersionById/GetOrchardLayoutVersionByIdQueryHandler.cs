using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersionById;

internal sealed class GetOrchardLayoutVersionByIdQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardLayoutVersionQueries layoutVersionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardLayoutVersionByIdQuery, Result<OrchardLayoutVersionDetailDto>>
{
    public async Task<Result<OrchardLayoutVersionDetailDto>> Handle(
        GetOrchardLayoutVersionByIdQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<OrchardLayoutVersionDetailDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        return await layoutVersionQueries.GetDetailByIdAsync(orchard.Id, request.VersionId, ct);
    }
}
