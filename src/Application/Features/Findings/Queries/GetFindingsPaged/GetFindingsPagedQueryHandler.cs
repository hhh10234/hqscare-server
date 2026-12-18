using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.Inspections.Common;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingsPaged;

internal sealed class GetFindingsPagedQueryHandler(
    IOrchardQueries orchardQueries,
    IFindingQueries findingQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetFindingsPagedQuery, Result<PaginatedList<FindingSummaryResponse>>>
{
    public async Task<Result<PaginatedList<FindingSummaryResponse>>> Handle(
        GetFindingsPagedQuery request,
        CancellationToken cancellationToken)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, cancellationToken))
        {
            return Result.Failure<PaginatedList<FindingSummaryResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        List<FindingStatus>? statuses = null;
        if (request.Status is not null && FindingStatusListParser.TryParseList(request.Status, out var parsedStatuses))
        {
            statuses = parsedStatuses;
        }

        InspectionScope? affectedScope = null;
        if (request.AffectedScope is not null && WireEnumParser.TryParseExact<InspectionScope>(request.AffectedScope, out var parsedScope))
        {
            affectedScope = parsedScope;
        }

        var page = await findingQueries.GetPagedAsync(
            request.OrchardId,
            request.PageNumber,
            request.PageSize,
            statuses,
            request.IsUnresolved,
            affectedScope,
            request.FromDate,
            request.ToDate,
            cancellationToken);

        return Result.Success(page);
    }
}
