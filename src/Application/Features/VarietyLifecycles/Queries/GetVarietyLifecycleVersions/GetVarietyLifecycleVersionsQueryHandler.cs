using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;

internal sealed class GetVarietyLifecycleVersionsQueryHandler(
    IVarietyLifecycleQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetVarietyLifecycleVersionsQuery, Result<IReadOnlyList<VarietyLifecycleVersionResponse>>>
{
    public async Task<Result<IReadOnlyList<VarietyLifecycleVersionResponse>>> Handle(
        GetVarietyLifecycleVersionsQuery request,
        CancellationToken cancellationToken)
    {
        var isCoopRep = currentUser.IsInRole(Roles.CooperativeRepresentative);
        var versions = await queries.GetVersionsByLifecycleIdAsync(
            currentUser.Id,
            isCoopRep,
            request.Id,
            request.OrchardId,
            cancellationToken);

        if (versions is null)
        {
            return Result.Failure<IReadOnlyList<VarietyLifecycleVersionResponse>>(VarietyLifecycleErrors.NotFound(request.Id));
        }

        return Result.Success(versions);
    }
}
