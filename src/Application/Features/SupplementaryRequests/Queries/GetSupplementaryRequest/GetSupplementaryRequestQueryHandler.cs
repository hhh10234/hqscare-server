using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;

internal sealed class GetSupplementaryRequestQueryHandler(ISupplementaryRequestQueries queries, ICurrentUser actor)
    : IRequestHandler<GetSupplementaryRequestQuery, Result<SupplementaryRequestDetailResponse>>
{
    public async Task<Result<SupplementaryRequestDetailResponse>> Handle(GetSupplementaryRequestQuery request, CancellationToken ct)
    {
        var detail = await queries.GetDetailAsync(request.Id, actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), ct);
        return detail is null ? Result.Failure<SupplementaryRequestDetailResponse>(SupplementaryRequestErrors.NotFound(request.Id)) : Result.Success(detail);
    }
}
