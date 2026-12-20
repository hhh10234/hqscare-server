using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersions;

internal sealed class GetOrchardLayoutVersionsQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardQueries orchardQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOrchardLayoutVersionsQuery, Result<PaginatedList<OrchardLayoutVersionSummaryResponse>>>
{
    public async Task<Result<PaginatedList<OrchardLayoutVersionSummaryResponse>>> Handle(
        GetOrchardLayoutVersionsQuery request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<OrchardLayoutVersionSummaryResponse>>(
                MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var page = await orchardQueries.GetLayoutVersionsPagedAsync(
            orchard.Id,
            request.PageNumber,
            request.PageSize,
            request.CropSeasonId,
            request.SourceType,
            ct);

        return Result.Success(page);
    }
}
