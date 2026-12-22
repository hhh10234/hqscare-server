using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeCareTaskQueries : ICareTaskQueries
{
    public CareTaskDetailResponse? DetailResponse { get; set; }
    public PaginatedList<CareTaskSummaryResponse>? PagedResponse { get; set; }

    public int GetPagedCallCount { get; private set; }
    public Guid LastMemberOrchardId { get; private set; }
    public int LastPageNumber { get; private set; }
    public int LastPageSize { get; private set; }
    public CareTaskStatus? LastStatus { get; private set; }
    public CareTaskType? LastTaskType { get; private set; }
    public Guid? LastZoneId { get; private set; }
    public Guid? LastCropSeasonId { get; private set; }
    public DateOnly? LastFromDate { get; private set; }
    public DateOnly? LastToDate { get; private set; }
    public bool LastIsOverdueOnly { get; private set; }
    public DateOnly LastTodayInVietnam { get; private set; }
    public CancellationToken LastCancellationToken { get; private set; }

    public int GetByIdCallCount { get; private set; }
    public Guid LastGetByIdId { get; private set; }
    public Guid LastGetByIdOwnerId { get; private set; }
    public DateOnly LastGetByIdTodayInVietnam { get; private set; }
    public CancellationToken LastGetByIdCancellationToken { get; private set; }

    public Task<PaginatedList<CareTaskSummaryResponse>> GetPagedAsync(
        Guid memberOrchardId,
        int pageNumber,
        int pageSize,
        CareTaskStatus? status,
        CareTaskType? taskType,
        Guid? zoneId,
        Guid? cropSeasonId,
        DateOnly? fromDate,
        DateOnly? toDate,
        bool isOverdueOnly,
        DateOnly todayInVietnam,
        CancellationToken ct = default)
    {
        GetPagedCallCount++;
        LastMemberOrchardId = memberOrchardId;
        LastPageNumber = pageNumber;
        LastPageSize = pageSize;
        LastStatus = status;
        LastTaskType = taskType;
        LastZoneId = zoneId;
        LastCropSeasonId = cropSeasonId;
        LastFromDate = fromDate;
        LastToDate = toDate;
        LastIsOverdueOnly = isOverdueOnly;
        LastTodayInVietnam = todayInVietnam;
        LastCancellationToken = ct;

        return Task.FromResult(PagedResponse ?? new PaginatedList<CareTaskSummaryResponse>([], 0, pageNumber, pageSize));
    }

    public Task<PaginatedList<CareTaskProgressUpdateResponse>?> GetProgressUpdatesAsync(
        Guid id, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task<CareTaskDetailResponse?> GetByIdAsync(
        Guid id,
        Guid ownerId,
        DateOnly todayInVietnam,
        CancellationToken ct = default)
    {
        GetByIdCallCount++;
        LastGetByIdId = id;
        LastGetByIdOwnerId = ownerId;
        LastGetByIdTodayInVietnam = todayInVietnam;
        LastGetByIdCancellationToken = ct;

        return Task.FromResult(DetailResponse);
    }

    // Labor-cost reads are covered by GetTaskLaborCostQueryHandlerTests; the care-task management tests never call this.
    public Task<TaskLaborCostResponse?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default)
        => throw new NotSupportedException();

    public Task<PaginatedList<ExecutedCareTaskResponse>> GetExecutedPagedAsync(
        Guid orchardId, CareTaskStatus? status, bool? laborCostRecorded, DateOnly? fromDate, DateOnly? toDate,
        int pageNumber, int pageSize, CancellationToken ct = default)
        => throw new NotSupportedException();
}

public sealed class CountingTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
{
    private DateTimeOffset _utcNow = initialUtcNow;
    public int ReadCount { get; private set; }

    public override DateTimeOffset GetUtcNow()
    {
        ReadCount++;
        return _utcNow;
    }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void SetUtcNow(DateTimeOffset utcNow)
    {
        _utcNow = utcNow;
    }
}

public sealed class FakeCareTaskRepository : ICareTaskRepository
{
    public List<CareTask> Tasks { get; } = [];

    public Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));
    }

    public Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));
    }

    public Task<CareTask?> GetForCancellationAsync(Guid id, CancellationToken ct = default)
        => GetByIdAsync(id, ct);

    public Task<bool> HasOtherNonCancelledTasksForExpectedCareAsync(
        Guid expectedCareId, Guid excludedTaskId, CancellationToken ct = default)
        => Task.FromResult(Tasks.Any(task => task.ExpectedCareId == expectedCareId
            && task.Id != excludedTaskId
            && task.Status != CareTaskStatus.Cancelled));

    public Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default)
    {
        return Task.FromResult(Tasks.Any(t => t.FindingId == findingId && t.Status != CareTaskStatus.Completed && t.Status != CareTaskStatus.Verified && t.Status != CareTaskStatus.Cancelled));
    }

    public Task<CareTask?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        return Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id));
    }

    public Task AddAsync(CareTask careTask, CancellationToken ct = default)
    {
        Tasks.Add(careTask);
        return Task.CompletedTask;
    }

    public static void SetRowVersion(CareTask task, byte[] rowVersion)
    {
        typeof(CareTask).GetProperty(nameof(CareTask.RowVersion))!.SetValue(task, rowVersion);
    }
}

public sealed class FakeCropSeasonRepository : ICropSeasonRepository, ICropSeasonCloseRepository
{
    public List<CropSeason> Seasons { get; } = [];
    public bool HasUnfinishedTasksForSeasonResult { get; set; }

    public Task<(byte[] RowVersion, Guid? ActiveStageId)?> GetClosePrecheckAsync(
        Guid id, Guid ownerId, CancellationToken ct = default)
    {
        var season = Seasons.FirstOrDefault(s => s.Id == id && s.Zone?.MemberOrchard?.OwnerId == ownerId);
        return Task.FromResult<(byte[] RowVersion, Guid? ActiveStageId)?>(season is null ? null :
            (season.RowVersion, season.Stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active)?.Id));
    }

    public Task<(CropSeason? Season, Guid OrchardId, bool HasUnfinishedTasks)> GetForCloseAsync(
        Guid id, Guid ownerId, DateOnly endDate, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var season = Seasons.FirstOrDefault(s => s.Id == id && s.Zone?.MemberOrchard?.OwnerId == ownerId);
        return Task.FromResult((season, season?.Zone?.MemberOrchardId ?? Guid.Empty, HasUnfinishedTasksForSeasonResult));
    }

    public Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Seasons.FirstOrDefault(s => s.Id == id));
    }

    public Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Seasons.FirstOrDefault(s => s.Id == id));
    }

    public Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        return Task.FromResult(Seasons.FirstOrDefault(s => s.Id == id));
    }

    public Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(Seasons.FirstOrDefault(s => s.ZoneId == zoneId && s.VarietyId == varietyId && s.Status == CropSeasonStatus.Active));
    }

    public Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(Seasons.Any(s => s.ZoneId == zoneId && s.VarietyId == varietyId && s.Status == CropSeasonStatus.Active));
    }

    public Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
    {
        Seasons.Add(cropSeason);
        return Task.CompletedTask;
    }

    public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages)
    {
    }
}
