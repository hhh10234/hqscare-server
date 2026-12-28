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

namespace HQSCare.Application.Features.Settlements.Commands.IssueStatements;

internal sealed class IssueStatementsCommandHandler(ISettlementContext context, OfferNotifier notifier, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<IssueStatementsCommand, Result<IReadOnlyList<SettlementMutationResponse>>>
{
    public async Task<Result<IReadOnlyList<SettlementMutationResponse>>> Handle(IssueStatementsCommand command, CancellationToken ct)
    {
        var facts = await context.GetFactsAsync(command.OutputContractId, ct);
        if (facts is null)
        {
            return Fail(OutputContractErrors.NotFound(command.OutputContractId));
        }
        if (SettlementSources.Blocked(facts) is { } blocked)
        {
            return Fail(blocked);
        }

        var statements = await context.GetStatementsAsync(command.OutputContractId, ct);
        var sequence = statements.Count(s => s.StatementNumber is not null);
        var owners = await context.GetOwnersAsync(facts.Orchards.Select(o => o.OrchardId).ToArray(), ct);
        var now = clock.GetUtcNow();
        var issued = new List<SettlementMutationResponse>(command.Statements.Count);
        foreach (var requested in command.Statements)
        {
            var statement = statements.SingleOrDefault(s => s.Id == requested.Id);
            if (statement is null)
            {
                return Fail(SettlementStatementErrors.NotFound(requested.Id));
            }
            if (statement.Status != SettlementStatementStatus.Draft)
            {
                return Fail(SettlementStatementErrors.InvalidStatus);
            }
            if (!statement.RowVersion.SequenceEqual(requested.RowVersion))
            {
                return Fail(CommonErrors.ConcurrencyConflict);
            }
            var orchard = facts.Orchards.SingleOrDefault(o => o.OrchardId == statement.MemberOrchardId);
            var current = orchard is null ? null : SettlementSources.Calculate(statement.Kind, orchard);
            if (current is not { IsSuccess: true } || !statement.Matches(current.Value))
            {
                return Fail(SettlementStatementErrors.DraftOutdated);
            }
            var number = $"{facts.ContractCode}-BK{++sequence:00}";
            var locked = statement.Issue(number, now);
            if (locked.IsFailure)
            {
                return Fail(locked.Error);
            }
            foreach (var line in await context.GetReturnLinesAsync(command.OutputContractId, statement.MemberOrchardId, null, ct))
            {
                line.SettleIn(statement.Id);
            }
            await histories.AddAsync(ChangeHistory.Create(SettlementMessage.EntityType, statement.Id, "Update", "Status,StatementNumber,IssuedAt",
                JsonSerializer.Serialize(new { Status = SettlementStatementStatus.Draft }),
                JsonSerializer.Serialize(new { statement.Status, statement.StatementNumber, statement.IssuedAt, statement.SaleAmount,
                    statement.DeductionAmount, statement.PayableAmount, statement.OutstandingBalance }), null,
                actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
            await notifier.ToOwnerAsync(owners.GetValueOrDefault(statement.MemberOrchardId), "SettlementStatementIssued",
                SettlementMessage.Issued(number, statement.PayableAmount), SettlementMessage.EntityType, statement.Id, now, ct);
            issued.Add(new SettlementMutationResponse(statement.Id, statement.Status, number, statement.PayableAmount));
        }
        return Result.Success<IReadOnlyList<SettlementMutationResponse>>(issued);
    }

    private static Result<IReadOnlyList<SettlementMutationResponse>> Fail(Error error) =>
        Result.Failure<IReadOnlyList<SettlementMutationResponse>>(error);
}
