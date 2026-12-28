using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Application.Features.Settlements.Common;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Settlements.Commands.RespondToStatement;

internal sealed class RespondToStatementCommandHandler(ISettlementContext context, OfferNotifier notifier, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RespondToStatementCommand, Result<SettlementMutationResponse>>
{
    public async Task<Result<SettlementMutationResponse>> Handle(RespondToStatementCommand command, CancellationToken ct)
    {
        // Fail-closed: a draft or another orchard's statement does not exist for this owner.
        var statement = await context.GetOwnAsync(command.OrchardId, command.StatementId, actor.Id, ct);
        if (statement is null || statement.Status == SettlementStatementStatus.Draft)
        {
            return Result.Failure<SettlementMutationResponse>(SettlementStatementErrors.NotFound(command.StatementId));
        }
        if (!statement.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SettlementMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        var confirm = command.Action == RespondToStatementCommand.ConfirmAction;
        var now = clock.GetUtcNow();
        var responded = confirm ? statement.Confirm(now) : statement.Dispute(command.Reason, now);
        if (responded.IsFailure)
        {
            return Result.Failure<SettlementMutationResponse>(responded.Error);
        }
        await histories.AddAsync(ChangeHistory.Create(SettlementMessage.EntityType, statement.Id, "Update", "Status,RespondedAt",
            JsonSerializer.Serialize(new { Status = SettlementStatementStatus.Issued }),
            JsonSerializer.Serialize(new { statement.Status, statement.RespondedAt }), statement.DisputeReason, actor.Id, ActorType.User, now,
            clientIp: ip.ClientIp), ct);
        var orchard = await context.GetOrchardNameAsync(statement.MemberOrchardId, ct);
        await notifier.ToCooperativeAsync(confirm ? "SettlementStatementConfirmed" : "SettlementStatementDisputed",
            confirm ? SettlementMessage.Confirmed(orchard, statement.StatementNumber!) : SettlementMessage.Disputed(orchard, statement.StatementNumber!),
            SettlementMessage.EntityType, statement.Id, now, ct);
        return Result.Success(new SettlementMutationResponse(statement.Id, statement.Status, statement.StatementNumber, statement.PayableAmount));
    }
}
