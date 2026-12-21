using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OperationalExpenses.Commands.ChangeOperationalExpense;

internal sealed class ChangeOperationalExpenseCommandHandler(
    IMemberOrchardRepository orchards, IOperationalExpenseRepository expenses,
    IChangeHistoryRepository history, ICurrentUser currentUser,
    TimeProvider clock, IClientIpProvider ip) : IRequestHandler<ChangeOperationalExpenseCommand, Result>
{
    public async Task<Result> Handle(ChangeOperationalExpenseCommand command, CancellationToken ct)
    {
        var orchard = await orchards.GetByIdAsync(command.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(command.OrchardId));
        }

        var expense = await expenses.GetByIdAsync(command.ExpenseId, ct);
        if (expense is null || expense.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(OperationalExpenseErrors.NotFound(command.ExpenseId));
        }

        if (!RowVersionHelper.TryParse(command.RowVersion, out var original) || !expense.RowVersion.AsSpan().SequenceEqual(original))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var before = Snapshot(expense);
        var now = clock.GetUtcNow();
        if (command.Correction is { } correction)
        {
            expense.Correct(correction.ExpenseDate, correction.Amount, correction.Category, correction.Note);
        }
        else
        {
            expense.Void(currentUser.Id, now);
        }

        var after = Snapshot(expense);
        if (before != after)
        {
            await history.AddAsync(ChangeHistory.Create(nameof(OperationalExpense), expense.Id,
                "Update", command.Correction is null ? "IsDeleted" : "ExpenseDate,Amount,Category,Note",
                before, after, reason: command.Reason.Trim(), changedBy: currentUser.Id, actorType: ActorType.User,
                changedAt: now, clientIp: ip.ClientIp), ct);
        }

        return Result.Success();
    }

    private static string Snapshot(OperationalExpense expense) => JsonSerializer.Serialize(new
    {
        expense.ExpenseDate, expense.Amount, expense.Category, expense.Note, expense.IsDeleted
    });
}
