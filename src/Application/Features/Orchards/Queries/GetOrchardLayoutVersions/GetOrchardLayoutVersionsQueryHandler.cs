using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;

internal sealed class GetOrchardLayoutVersionsQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardLayoutVersionQueries layoutVersionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardLayoutVersionsQuery, Result<PaginatedList<OrchardLayoutVersionSummaryDto>>>
{
    public async Task<Result<PaginatedList<OrchardLayoutVersionSummaryDto>>> Handle(
        GetOrchardLayoutVersionsQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<OrchardLayoutVersionSummaryDto>>(
                MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var page = await layoutVersionQueries.GetPagedAsync(
            orchard.Id,
            request.PageNumber,
            request.PageSize,
            request.CropSeasonId,
            request.SourceType,
            ct);

        return Result.Success(page);
    }
}
