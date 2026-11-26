using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;

internal sealed class GetSupplementaryRequestQueryHandler(ISupplementaryRequestQueries queries, ICurrentUser actor)
    : IRequestHandler<GetSupplementaryRequestQuery, Result<SupplementaryRequestDetailDto>>
{
    public async Task<Result<SupplementaryRequestDetailDto>> Handle(GetSupplementaryRequestQuery request, CancellationToken ct)
    {
        var detail = await queries.GetDetailAsync(request.Id, actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), ct);
        return detail is null ? Result.Failure<SupplementaryRequestDetailDto>(SupplementaryRequestErrors.NotFound(request.Id)) : Result.Success(detail);
    }
}
