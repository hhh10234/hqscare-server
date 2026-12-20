using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareTaskRepository(ApplicationDbContext context)
    : ICareTaskRepository
{
    public Task<DateOnly?> GetEarliestCancelledDateAsync(Guid expectedCareId, int occurrenceNumber, CancellationToken ct)
        => context.CareTasks.AsNoTracking()
            .Where(task => task.ExpectedCareId == expectedCareId
                && (task.ExpectedCareOccurrenceNumber ?? 1) == occurrenceNumber
                && task.TaskType == CareTaskType.RoutineCare && task.Status == CareTaskStatus.Cancelled && task.ExecutionDate != null)
            .OrderBy(task => task.ExecutionDate)
            .Select(task => task.ExecutionDate)
            .FirstOrDefaultAsync(ct);

    public Task<DateTimeOffset?> GetLatestVerificationAsync(Guid expectedCareId, CancellationToken ct)
        => context.CareTasks.AsNoTracking()
            .Where(task => task.ExpectedCareId == expectedCareId && task.Status == CareTaskStatus.Verified && task.VerifiedAt != null)
            .OrderByDescending(task => task.VerifiedAt)
            .Select(task => task.VerifiedAt)
            .FirstOrDefaultAsync(ct);

    public async Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CareTasks
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<CareTask?> GetByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default)
        => context.CareTasks.AsNoTracking().FirstOrDefaultAsync(task => task.Id == id, ct);

    public async Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var careTask = await context.CareTasks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (careTask is not null)
        {
            context.Entry(careTask).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return careTask;
    }

    public async Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CareTasks
            .Include(x => x.TargetPlants)
                .ThenInclude(tp => tp.Plant)
            .Include(x => x.AssignedWorkers)
                .ThenInclude(aw => aw.Worker)
            .Include(x => x.Resources)
                .ThenInclude(r => r.InventoryItem)
            .Include(x => x.ProgressUpdates)
            .Include(x => x.CropSeasonStage)
            .Include(x => x.ExpectedCare)
                .ThenInclude(ec => ec!.CareAction)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<CareTask?> GetForStartAsync(Guid id, CancellationToken ct = default)
        => context.CareTasks.AsTracking()
            .Include(task => task.ExpectedCare)
            .FirstOrDefaultAsync(task => task.Id == id, ct);

    public Task<CareTask?> GetForVerificationAsync(Guid id, CancellationToken ct = default)
        => context.CareTasks
            .AsSingleQuery()
            .Include(x => x.Resources)
                .ThenInclude(r => r.InventoryItem)
            .Include(x => x.CropSeasonStage)
            .Include(x => x.ExpectedCare)
                .ThenInclude(ec => ec!.CareAction)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<CareTask?> GetForCancellationAsync(Guid id, CancellationToken ct = default)
        => context.CareTasks
            .AsSingleQuery()
            .Include(x => x.Resources)
                .ThenInclude(r => r.InventoryItem)
            .Include(x => x.ExpectedCare)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AnyAsync(x => x.FindingId == findingId
                && x.Status != CareTaskStatus.Verified
                && x.Status != CareTaskStatus.Cancelled, ct);
    }

    public Task<bool> HasOtherNonCancelledTasksForExpectedCareAsync(
        Guid expectedCareId, Guid excludedTaskId, CancellationToken ct = default)
        => HasOtherNonCancelledTasksAsync(expectedCareId, null, excludedTaskId, ct);

    public Task<bool> HasOtherNonCancelledTasksForExpectedCareOccurrenceAsync(
        Guid expectedCareId, int occurrenceNumber, Guid excludedTaskId, CancellationToken ct = default)
        => HasOtherNonCancelledTasksAsync(expectedCareId, occurrenceNumber, excludedTaskId, ct);

    private Task<bool> HasOtherNonCancelledTasksAsync(
        Guid expectedCareId, int? occurrenceNumber, Guid excludedTaskId, CancellationToken ct)
        => context.CareTasks.AsNoTracking().AnyAsync(task => task.ExpectedCareId == expectedCareId
            && (occurrenceNumber == null || task.ExpectedCareOccurrenceNumber == null || task.ExpectedCareOccurrenceNumber == occurrenceNumber)
            && task.Id != excludedTaskId && task.Status != CareTaskStatus.Cancelled
            && task.Status != CareTaskStatus.PendingScheduling, ct);

    public async Task AddNewScheduleDetailsAsync(CareTask task, CancellationToken ct)
    {
        // These children have assigned identifiers and belong to a task that was already tracked.
        await context.CareTaskPlants.AddRangeAsync(task.TargetPlants, ct);
        await context.TaskResources.AddRangeAsync(task.Resources, ct);
    }

    public Task<bool> HasPlanGeneratedTaskForOccurrenceAsync(Guid expectedCareId, int occurrenceNumber, bool includeCancelled, CancellationToken ct = default)
        => context.CareTasks.AsNoTracking().AnyAsync(task => task.IsPlanGenerated
            && task.ExpectedCareId == expectedCareId && task.ExpectedCareOccurrenceNumber == occurrenceNumber
            && (includeCancelled || task.Status != CareTaskStatus.Cancelled), ct);

    public Task AddRangeAsync(IReadOnlyCollection<CareTask> careTasks, CancellationToken ct = default)
        => context.CareTasks.AddRangeAsync(careTasks, ct);

    public async Task AddAsync(CareTask careTask, CancellationToken ct = default)
    {
        await context.CareTasks.AddAsync(careTask, ct);
    }
}
