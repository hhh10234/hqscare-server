using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses.Contracts;

public sealed record CreateOperationalExpenseRequest(
    DateOnly? ExpenseDate,
    decimal? Amount,
    ExpenseCategory? Category,
    string? Note,
    Guid? RelatedCareTaskId,
    Guid? RelatedZoneId,
    Guid? RelatedCropSeasonId);
