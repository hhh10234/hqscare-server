using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Settlements.Common;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Settlements.Commands.UpdateStatementDeductions;

internal sealed class UpdateStatementDeductionsCommandHandler(ISettlementContext context, IChangeHistoryRepository histories, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<UpdateStatementDeductionsCommand, Result<SettlementMutationResponse>>
{
    public async Task<Result<SettlementMutationResponse>> Handle(UpdateStatementDeductionsCommand command, CancellationToken ct)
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
        var adjusted = statement.AdjustDeductions(command.ExcludedInputHandoverLineIds,
            command.OtherDeductions.Select(o => new OtherDeductionInput(o.Description, o.Amount!.Value)).ToArray());
        if (adjusted.IsFailure)
        {
            return Result.Failure<SettlementMutationResponse>(adjusted.Error);
        }
        await histories.AddAsync(ChangeHistory.Create(SettlementMessage.EntityType, statement.Id, "Update", "Deductions", null,
            JsonSerializer.Serialize(new { command.ExcludedInputHandoverLineIds, command.OtherDeductions, statement.DeductionAmount, statement.PayableAmount }),
            null, actor.Id, ActorType.User, clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        return Result.Success(new SettlementMutationResponse(statement.Id, statement.Status, statement.StatementNumber, statement.PayableAmount));
    }
}
