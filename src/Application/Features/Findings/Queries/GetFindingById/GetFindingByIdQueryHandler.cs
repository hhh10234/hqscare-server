using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingById;

internal sealed class GetFindingByIdQueryHandler(
    IOrchardQueries orchardQueries,
    IFindingQueries findingQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetFindingByIdQuery, Result<FindingDetailResponse>>
{
    public async Task<Result<FindingDetailResponse>> Handle(
        GetFindingByIdQuery request,
        CancellationToken cancellationToken)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, cancellationToken))
        {
            return Result.Failure<FindingDetailResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var detail = await findingQueries.GetByIdAsync(request.OrchardId, request.FindingId, cancellationToken);
        if (detail is null)
        {
            return Result.Failure<FindingDetailResponse>(FindingErrors.NotFound(request.FindingId));
        }

        return Result.Success(detail);
    }
}
