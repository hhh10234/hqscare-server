using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Application.Features.Inspections;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingsPaged;

internal sealed class GetFindingsPagedQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IFindingQueries findingQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetFindingsPagedQuery, Result<PaginatedList<FindingSummaryDto>>>
{
    public async Task<Result<PaginatedList<FindingSummaryDto>>> Handle(
        GetFindingsPagedQuery request,
        CancellationToken cancellationToken)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<FindingSummaryDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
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
            orchard.Id,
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
