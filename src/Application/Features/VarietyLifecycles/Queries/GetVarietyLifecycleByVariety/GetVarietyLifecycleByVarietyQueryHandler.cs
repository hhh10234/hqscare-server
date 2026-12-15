using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;

internal sealed class GetVarietyLifecycleByVarietyQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecycleByVarietyQuery, Result<VarietyLifecycleDetailResponse>>
{
    public async Task<Result<VarietyLifecycleDetailResponse>> Handle(
        GetVarietyLifecycleByVarietyQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var detail = await queries.GetCurrentByVarietyAsync(
            currentUser.Id,
            isCoopRep,
            request.VarietyId,
            request.OrchardId,
            cancellationToken);

        if (detail is null)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(request.VarietyId));
        }

        return Result.Success(detail);
    }
}
