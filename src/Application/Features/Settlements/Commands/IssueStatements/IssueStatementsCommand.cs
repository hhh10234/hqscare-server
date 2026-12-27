using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Commands.IssueStatements;

// UC-097 steps 4-6: numbers, locks and sends the reviewed drafts; all of them or none.
public sealed record IssueStatementsCommand(Guid OutputContractId, IReadOnlyList<StatementVersionBody> Statements)
    : ICommand<Result<IReadOnlyList<SettlementMutationResponse>>>, IContractMutationCommand;
