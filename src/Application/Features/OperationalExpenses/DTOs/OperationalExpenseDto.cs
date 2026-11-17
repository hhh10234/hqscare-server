using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses.DTOs;

public sealed record OperationalExpenseDto(
    Guid Id,
    DateOnly ExpenseDate,
    decimal Amount,
    ExpenseCategory Category,
    string? Note,
    Guid? RelatedCareTaskId,
    CareTaskType? RelatedCareTaskType,
    DateOnly? RelatedCareTaskExecutionDate,
    Guid? RelatedZoneId,
    string? RelatedZoneName,
    Guid? RelatedCropSeasonId,
    string? RelatedCropSeasonName,
    byte[] RowVersion);
