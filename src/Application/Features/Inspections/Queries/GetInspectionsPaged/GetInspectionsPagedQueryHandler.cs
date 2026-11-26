using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Inspections.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;

internal sealed class GetInspectionsPagedQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IInspectionQueries inspectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInspectionsPagedQuery, Result<PaginatedList<InspectionSummaryDto>>>
{
    public async Task<Result<PaginatedList<InspectionSummaryDto>>> Handle(
        GetInspectionsPagedQuery request,
        CancellationToken cancellationToken)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<InspectionSummaryDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        InspectionScope? scope = null;
        if (request.Scope is not null && WireEnumParser.TryParseExact<InspectionScope>(request.Scope, out var parsedScope))
        {
            scope = parsedScope;
        }

        InspectionOutcome? outcome = null;
        if (request.Result is not null && WireEnumParser.TryParseExact<InspectionOutcome>(request.Result, out var parsedOutcome))
        {
            outcome = parsedOutcome;
        }

        var page = await inspectionQueries.GetPagedAsync(
            orchard.Id,
            request.PageNumber,
            request.PageSize,
            scope,
            outcome,
            request.FromDate,
            request.ToDate,
            cancellationToken);

        return Result.Success(page);
    }
}
