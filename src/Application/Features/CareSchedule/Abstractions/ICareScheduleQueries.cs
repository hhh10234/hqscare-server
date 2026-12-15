using HQSCare.Application.Features.CareSchedule.Contracts;

namespace HQSCare.Application.Features.CareSchedule;

public interface ICareScheduleQueries
{
    Task<CareScheduleResponse?> GetScheduleTimelineAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? stageId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? careType,
        string? status,
        string? operationalState,
        int pageNumber,
        int pageSize,
        DateOnly asOfDate,
        CancellationToken ct = default);
}
