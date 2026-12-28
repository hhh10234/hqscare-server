using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Settlements.Commands.RespondToStatement;

// UC-098: the owner confirms ("Confirm") or disputes ("Dispute", reason required) an issued statement.
public sealed record RespondToStatementCommand(Guid OrchardId, Guid StatementId, byte[] RowVersion, string? Action, string? Reason)
    : ICommand<Result<SettlementMutationResponse>>, IOfferMutationCommand
{
    public const string ConfirmAction = "Confirm";
    public const string DisputeAction = "Dispute";

    public Guid OutputContractId => Guid.Empty;
    public OfferTarget Target => OfferTarget.SettlementStatement;
    public Guid TargetId => StatementId;
}
