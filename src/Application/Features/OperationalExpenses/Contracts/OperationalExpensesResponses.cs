using System.Text.Json.Serialization;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses.Contracts;

public sealed record CreateOperationalExpenseResponse(Guid Id);

public sealed record OperationalExpenseResponse(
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
    byte[] RowVersion)
{
    /// <summary>The 20 most recent corrections, newest first. Included on detail reads.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CorrectionHistoryEntryResponse>? RecentCorrections { get; init; }
}
