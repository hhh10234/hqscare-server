using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Settlements.Queries.GetOrchardStatements;

internal sealed class GetOrchardStatementsQueryHandler(ISettlementContext context, ICurrentUser actor)
    : IRequestHandler<GetOrchardStatementsQuery, Result<PaginatedList<OrchardSettlementStatementResponse>>>
{
    public async Task<Result<PaginatedList<OrchardSettlementStatementResponse>>> Handle(GetOrchardStatementsQuery query, CancellationToken ct)
    {
        var page = await context.ListForOrchardAsync(query.OrchardId, actor.Id, query.PageNumber, query.PageSize, ct);
        return page is null
            ? Result.Failure<PaginatedList<OrchardSettlementStatementResponse>>(MemberOrchardErrors.NotFound(query.OrchardId))
            : Result.Success(page);
    }
}
