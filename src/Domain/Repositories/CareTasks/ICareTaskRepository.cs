using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ICareTaskRepository
{
    Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<CareTask?> GetByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default)
        => GetByIdAsync(id, ct);
    Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task<CareTask?> GetForStartAsync(Guid id, CancellationToken ct = default)
        => GetWithDetailsByIdAsync(id, ct);
    Task<CareTask?> GetForVerificationAsync(Guid id, CancellationToken ct = default)
        => GetWithDetailsByIdAsync(id, ct);
    Task<CareTask?> GetForCancellationAsync(Guid id, CancellationToken ct = default)
        => GetWithDetailsByIdAsync(id, ct);
    Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default);
    Task<bool> HasOtherNonCancelledTasksForExpectedCareAsync(Guid expectedCareId, Guid excludedTaskId, CancellationToken ct = default)
        => Task.FromResult(false);
    Task<bool> HasOtherNonCancelledTasksForExpectedCareOccurrenceAsync(
        Guid expectedCareId, int occurrenceNumber, Guid excludedTaskId, CancellationToken ct = default)
        => HasOtherNonCancelledTasksForExpectedCareAsync(expectedCareId, excludedTaskId, ct);
    Task AddAsync(CareTask careTask, CancellationToken ct = default);
    Task AddNewScheduleDetailsAsync(CareTask task, CancellationToken ct)
        => Task.CompletedTask;
    async Task AddRangeAsync(IReadOnlyCollection<CareTask> careTasks, CancellationToken ct = default)
    {
        foreach (var careTask in careTasks)
        {
            await AddAsync(careTask, ct);
        }
    }
    Task<bool> HasPlanGeneratedTaskForOccurrenceAsync(Guid expectedCareId, int occurrenceNumber, bool includeCancelled, CancellationToken ct = default)
        => Task.FromResult(false);
    Task<DateOnly?> GetEarliestCancelledDateAsync(Guid expectedCareId, int occurrenceNumber, CancellationToken ct)
        => Task.FromResult<DateOnly?>(null);
    Task<DateTimeOffset?> GetLatestVerificationAsync(Guid expectedCareId, CancellationToken ct)
        => Task.FromResult<DateTimeOffset?>(null);
}
