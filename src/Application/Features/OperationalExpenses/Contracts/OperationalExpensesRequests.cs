using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses.Contracts;

public sealed record CorrectOperationalExpenseRequest(
    DateOnly ExpenseDate, decimal Amount, ExpenseCategory Category, string? Note, string Reason, string RowVersion);

public sealed record VoidOperationalExpenseRequest(string Reason, string RowVersion);

public sealed record CreateOperationalExpenseRequest(
    DateOnly? ExpenseDate,
    decimal? Amount,
    ExpenseCategory? Category,
    string? Note,
    Guid? RelatedCareTaskId,
    Guid? RelatedZoneId,
    Guid? RelatedCropSeasonId);
