using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Queries.GetContractStatements;

// UC-097, UC-099: every statement of a contract, drafts included.
public sealed record GetContractStatementsQuery(Guid OutputContractId) : IQuery<Result<IReadOnlyList<SettlementStatementResponse>>>;
