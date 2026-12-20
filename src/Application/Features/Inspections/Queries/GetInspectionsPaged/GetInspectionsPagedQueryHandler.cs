using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.Inspections.Common;

namespace HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;

internal sealed class GetInspectionsPagedQueryHandler(
    IOrchardQueries orchardQueries,
    IInspectionQueries inspectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetInspectionsPagedQuery, Result<PaginatedList<InspectionSummaryResponse>>>
{
    public async Task<Result<PaginatedList<InspectionSummaryResponse>>> Handle(
        GetInspectionsPagedQuery request,
        CancellationToken cancellationToken)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, cancellationToken))
        {
            return Result.Failure<PaginatedList<InspectionSummaryResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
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
            request.OrchardId,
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
