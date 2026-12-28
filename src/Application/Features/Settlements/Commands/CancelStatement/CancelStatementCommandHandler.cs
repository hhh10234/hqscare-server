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

namespace HQSCare.Application.Features.Settlements.Commands.CancelStatement;

internal sealed class CancelStatementCommandHandler(ISettlementContext context, OfferNotifier notifier, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CancelStatementCommand, Result<SettlementMutationResponse>>
{
    public async Task<Result<SettlementMutationResponse>> Handle(CancelStatementCommand command, CancellationToken ct)
    {
        var statement = (await context.GetStatementsAsync(command.OutputContractId, ct)).SingleOrDefault(s => s.Id == command.StatementId);
        if (statement is null)
        {
            return Result.Failure<SettlementMutationResponse>(SettlementStatementErrors.NotFound(command.StatementId));
        }
        if (!statement.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<SettlementMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        var previous = statement.Status;
        var now = clock.GetUtcNow();
        var cancelled = statement.Cancel(command.Reason, now);
        if (cancelled.IsFailure)
        {
            return Result.Failure<SettlementMutationResponse>(cancelled.Error);
        }
        // The returns it counted have to be settled by the next statement.
        foreach (var line in await context.GetReturnLinesAsync(command.OutputContractId, statement.MemberOrchardId, statement.Id, ct))
        {
            line.SettleIn(null);
        }
        await histories.AddAsync(ChangeHistory.Create(SettlementMessage.EntityType, statement.Id, "Update", "Status,CancelledAt",
            JsonSerializer.Serialize(new { Status = previous }), JsonSerializer.Serialize(new { statement.Status, statement.CancelledAt }),
            statement.CancellationReason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        var owners = await context.GetOwnersAsync([statement.MemberOrchardId], ct);
        await notifier.ToOwnerAsync(owners.GetValueOrDefault(statement.MemberOrchardId), "SettlementStatementCancelled",
            SettlementMessage.Cancelled(statement.StatementNumber!), SettlementMessage.EntityType, statement.Id, now, ct);
        return Result.Success(new SettlementMutationResponse(statement.Id, statement.Status, statement.StatementNumber, statement.PayableAmount));
    }
}
