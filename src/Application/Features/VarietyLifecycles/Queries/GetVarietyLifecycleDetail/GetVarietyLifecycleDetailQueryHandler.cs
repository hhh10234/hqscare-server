using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;

internal sealed class GetVarietyLifecycleDetailQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecycleDetailQuery, Result<VarietyLifecycleDetailResponse>>
{
    public async Task<Result<VarietyLifecycleDetailResponse>> Handle(
        GetVarietyLifecycleDetailQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var detail = await queries.GetDetailByIdAsync(
            currentUser.Id,
            isCoopRep,
            request.Id,
            request.OrchardId,
            cancellationToken);

        if (detail is null)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        return Result.Success(detail);
    }
}
