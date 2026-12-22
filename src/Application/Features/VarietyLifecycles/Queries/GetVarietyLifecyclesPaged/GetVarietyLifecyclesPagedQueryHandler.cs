using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;

internal sealed class GetVarietyLifecyclesPagedQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecyclesPagedQuery, Result<PaginatedList<VarietyLifecycleSummaryResponse>>>
{
    public async Task<Result<PaginatedList<VarietyLifecycleSummaryResponse>>> Handle(
        GetVarietyLifecyclesPagedQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var result = await queries.GetPagedSummaryAsync(
            currentUser.Id,
            isCoopRep,
            request.VarietyId,
            request.Status,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
