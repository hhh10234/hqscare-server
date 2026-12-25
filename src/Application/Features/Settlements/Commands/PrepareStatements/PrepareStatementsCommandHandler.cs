using HQSCare.Application.Features.Settlements.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Settlements.Commands.PrepareStatements;

internal sealed class PrepareStatementsCommandHandler(ISettlementContext context) : IRequestHandler<PrepareStatementsCommand, Result>
{
    public async Task<Result> Handle(PrepareStatementsCommand command, CancellationToken ct)
    {
        var facts = await context.GetFactsAsync(command.OutputContractId, ct);
        if (facts is null)
        {
            return Result.Failure(OutputContractErrors.NotFound(command.OutputContractId));
        }
        if (SettlementSources.Blocked(facts) is { } blocked)
        {
            return Result.Failure(blocked);
        }

        var statements = await context.GetStatementsAsync(command.OutputContractId, ct);
        var drafts = 0;
        foreach (var orchard in facts.Orchards)
        {
            var own = statements.Where(s => s.MemberOrchardId == orchard.OrchardId).ToArray();
            var draft = own.SingleOrDefault(s => s.Status == SettlementStatementStatus.Draft);
            var active = own.Where(s => s.IsActive).ToArray();
            // An unpaid statement must be cancelled first; after payment only goods returned later are settled (D5).
            var unpaid = active.Any(s => s.Status != SettlementStatementStatus.Paid);
            var kind = active.Length == 0 ? SettlementStatementKind.Original : SettlementStatementKind.Adjustment;
            var calculated = unpaid ? null : SettlementSources.Calculate(kind, orchard);
            if (calculated is { IsFailure: true })
            {
                return Result.Failure(calculated.Error);
            }
            if (calculated is null || calculated.Value.Lines.Count == 0 || draft is not null && draft.Kind != kind)
            {
                if (draft is not null)
                {
                    context.Remove(draft);
                    draft = null;
                }
                if (calculated is null || calculated.Value.Lines.Count == 0)
                {
                    continue;
                }
            }
            if (draft is null)
            {
                await context.AddAsync(SettlementStatement.CreateDraft(command.OutputContractId, orchard.OrchardId, kind, calculated.Value), ct);
            }
            else if (draft.Refresh(calculated.Value) is { IsFailure: true } failed)
            {
                return failed;
            }
            drafts++;
        }
        return drafts == 0 ? Result.Failure(SettlementStatementErrors.NothingToSettle) : Result.Success();
    }
}
