using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Queries.GetOrchardStatements;

// UC-098: the statements sent to the owner's orchard, newest first.
public sealed record GetOrchardStatementsQuery(Guid OrchardId, int PageNumber = 1, int PageSize = 20)
    : IQuery<Result<PaginatedList<OrchardSettlementStatementResponse>>>, IPaginatedQuery;
