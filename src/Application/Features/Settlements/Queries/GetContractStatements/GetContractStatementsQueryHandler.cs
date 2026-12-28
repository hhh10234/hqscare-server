using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Settlements.Queries.GetContractStatements;

internal sealed class GetContractStatementsQueryHandler(ISettlementContext context)
    : IRequestHandler<GetContractStatementsQuery, Result<IReadOnlyList<SettlementStatementResponse>>>
{
    public async Task<Result<IReadOnlyList<SettlementStatementResponse>>> Handle(GetContractStatementsQuery query, CancellationToken ct)
    {
        var found = await context.ListForContractAsync(query.OutputContractId, ct);
        return found is null
            ? Result.Failure<IReadOnlyList<SettlementStatementResponse>>(OutputContractErrors.NotFound(query.OutputContractId))
            : Result.Success(found);
    }
}
