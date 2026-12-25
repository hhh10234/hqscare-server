using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Commands.CancelStatement;

// UC-097 step 5.1, GBR-151: withdraws a sent statement that is not paid yet, so the orchard can get a new one.
public sealed record CancelStatementCommand(Guid OutputContractId, Guid StatementId, byte[] RowVersion, string? Reason)
    : ICommand<Result<SettlementMutationResponse>>, IContractMutationCommand;
