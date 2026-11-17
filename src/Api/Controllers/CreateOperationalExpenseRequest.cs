using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record CreateOperationalExpenseRequest(
    DateOnly? ExpenseDate,
    decimal? Amount,
    ExpenseCategory? Category,
    string? Note,
    Guid? RelatedCareTaskId,
    Guid? RelatedZoneId,
    Guid? RelatedCropSeasonId);
