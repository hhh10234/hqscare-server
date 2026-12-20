using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;

public sealed record CreateOperationalExpenseCommand(
    Guid OrchardId,
    DateOnly? ExpenseDate,
    decimal? Amount,
    ExpenseCategory? Category,
    string? Note,
    Guid? RelatedCareTaskId,
    Guid? RelatedZoneId,
    Guid? RelatedCropSeasonId) : ICommand<Result<CreateOperationalExpenseResponse>>;
