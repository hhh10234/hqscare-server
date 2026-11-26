using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingById;

internal sealed class GetFindingByIdQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IFindingQueries findingQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetFindingByIdQuery, Result<FindingDetailDto>>
{
    public async Task<Result<FindingDetailDto>> Handle(
        GetFindingByIdQuery request,
        CancellationToken cancellationToken)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<FindingDetailDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var detail = await findingQueries.GetByIdAsync(orchard.Id, request.FindingId, cancellationToken);
        if (detail is null)
        {
            return Result.Failure<FindingDetailDto>(FindingErrors.NotFound(request.FindingId));
        }

        return Result.Success(detail);
    }
}
