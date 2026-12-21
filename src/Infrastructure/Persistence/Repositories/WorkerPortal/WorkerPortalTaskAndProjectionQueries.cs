using System.Globalization;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class WorkerPortalTaskAndProjectionQueries(
    ApplicationDbContext context,
    WorkerPortalLockCoordinator lockCoordinator,
    TimeProvider timeProvider) : IWorkerPortalTaskQueries, IWorkerCompletionProjectionQueries
{
    public Task<Result<WorkerTaskDetailResponse>> GetTaskDetailAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default)
        => ExecuteReadPinnedAsync(
            actor,
            async (_, task, innerCt) =>
            {
                var detailData = await context.CareTasks
                    .AsNoTracking()
                    .Where(t => t.Id == actor.TaskId)
                    .Select(t => new
                    {
                        t.Id,
                        t.TaskType,
                        t.Status,
                        t.ExecutionDate,
                        t.StartedAt,
                        t.WorkInstructions,
                        t.Notes,
                        t.ReworkReason,
                        t.RowVersion,
                        t.TargetScope,
                        ZoneId = t.TargetZone != null
                            ? (Guid?)t.TargetZone.Id
                            : t.TargetRow != null
                                ? (Guid?)t.TargetRow.ZoneId
                                : t.TargetPlant != null && t.TargetPlant.PlantPosition != null && t.TargetPlant.PlantPosition.PlantingRow != null
                                    ? (Guid?)t.TargetPlant.PlantPosition.PlantingRow.ZoneId
                                    : null,
                        ZoneName = t.TargetZone != null
                            ? t.TargetZone.ZoneName
                            : t.TargetRow != null && t.TargetRow.Zone != null
                                ? t.TargetRow.Zone.ZoneName
                                : t.TargetPlant != null && t.TargetPlant.PlantPosition != null && t.TargetPlant.PlantPosition.PlantingRow != null && t.TargetPlant.PlantPosition.PlantingRow.Zone != null
                                    ? t.TargetPlant.PlantPosition.PlantingRow.Zone.ZoneName
                                    : null,
                        RowId = t.TargetRow != null
                            ? (Guid?)t.TargetRow.Id
                            : t.TargetPlant != null && t.TargetPlant.PlantPosition != null
                                ? (Guid?)t.TargetPlant.PlantPosition.PlantingRowId
                                : null,
                        RowName = t.TargetRow != null
                            ? t.TargetRow.RowName
                            : t.TargetPlant != null && t.TargetPlant.PlantPosition != null && t.TargetPlant.PlantPosition.PlantingRow != null
                                ? t.TargetPlant.PlantPosition.PlantingRow.RowName
                                : null,
                        PlantId = t.TargetPlantId,
                        PositionCode = t.TargetPlant != null && t.TargetPlant.PlantPosition != null
                            ? (int?)t.TargetPlant.PlantPosition.PositionCode
                            : null
                    })
                    .SingleOrDefaultAsync(innerCt);

                if (detailData is null)
                {
                    return Result.Failure<WorkerTaskDetailResponse>(CareTaskErrors.NotFound(actor.TaskId));
                }

                var target = new WorkerTaskTargetResponse(
                    detailData.TargetScope!.Value.ToString(),
                    detailData.ZoneId,
                    detailData.ZoneName,
                    detailData.TargetScope is CareTaskTargetScope.Row or CareTaskTargetScope.Plant ? detailData.RowId : null,
                    detailData.TargetScope is CareTaskTargetScope.Row or CareTaskTargetScope.Plant ? detailData.RowName : null,
                    detailData.TargetScope == CareTaskTargetScope.Plant ? detailData.PlantId : null,
                    detailData.TargetScope == CareTaskTargetScope.Plant && detailData.PositionCode.HasValue
                        ? detailData.PositionCode.Value.ToString(CultureInfo.InvariantCulture)
                        : null);

                return Result.Success(new WorkerTaskDetailResponse(
                    detailData.Id,
                    detailData.TaskType.ToString(),
                    detailData.Status.ToString(),
                    detailData.ExecutionDate!.Value,
                    detailData.StartedAt,
                    detailData.WorkInstructions,
                    detailData.Notes,
                    detailData.ReworkReason,
                    RowVersionHelper.ToBase64(detailData.RowVersion),
                    target));
            },
            ct);

    public Task<Result<PaginatedList<WorkerProgressUpdateItemResponse>>> GetProgressUpdatesAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
        => ExecuteReadPinnedAsync(
            actor,
            async (_, _, innerCt) =>
            {
                var query = context.ProgressUpdates
                    .AsNoTracking()
                    .Where(p => p.CareTaskId == actor.TaskId);

                var totalCount = await query.CountAsync(innerCt);
                var offset = (pageNumber - 1) * pageSize;

                if (offset >= totalCount)
                {
                    return Result.Success(new PaginatedList<WorkerProgressUpdateItemResponse>(
                        [], totalCount, pageNumber, pageSize));
                }

                var rows = await query
                    .OrderByDescending(p => p.UpdateTime)
                    .ThenBy(p => p.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .Select(p => new
                    {
                        p.Id,
                        p.Note,
                        p.IssueFlag,
                        p.UpdateTime
                    })
                    .ToListAsync(innerCt);

                var items = rows
                    .Select(r => new WorkerProgressUpdateItemResponse(
                        r.Id,
                        r.Note,
                        r.IssueFlag.ToString(),
                        r.UpdateTime))
                    .ToList();

                return Result.Success(new PaginatedList<WorkerProgressUpdateItemResponse>(items, totalCount, pageNumber, pageSize));
            },
            ct);

    public Task<Result<PaginatedList<WorkerResourceItemResponse>>> GetResourcesAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
        => ExecuteReadPinnedAsync(
            actor,
            async (_, _, innerCt) =>
            {
                var query = context.TaskResources
                    .AsNoTracking()
                    .Where(r => r.CareTaskId == actor.TaskId);

                var totalCount = await query.CountAsync(innerCt);
                var offset = (pageNumber - 1) * pageSize;

                if (offset >= totalCount)
                {
                    return Result.Success(new PaginatedList<WorkerResourceItemResponse>(
                        [], totalCount, pageNumber, pageSize));
                }

                var items = await query
                    .OrderBy(r => r.InventoryItemId)
                    .Skip(offset)
                    .Take(pageSize)
                    .Select(r => new WorkerResourceItemResponse(
                        r.InventoryItemId,
                        r.InventoryItem!.ItemName,
                        r.InventoryItem.StockUnit!.Name,
                        r.PlannedQuantity))
                    .ToListAsync(innerCt);

                return Result.Success(new PaginatedList<WorkerResourceItemResponse>(items, totalCount, pageNumber, pageSize));
            },
            ct);

    public Task<Result<PaginatedList<WorkerTargetPlantItemResponse>>> GetTargetPlantsAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
        => ExecuteReadPinnedAsync(
            actor,
            async (_, task, innerCt) =>
            {
                var offset = (pageNumber - 1) * pageSize;

                var plantRowsQuery = task.TargetScope switch
                {
                    CareTaskTargetScope.SpecificPlants => context.CareTaskPlants
                        .AsNoTracking()
                        .Where(cp => cp.CareTaskId == actor.TaskId)
                        .Select(cp => new
                        {
                            cp.PlantId,
                            cp.Plant!.PlantPosition!.PositionCode,
                            RowName = cp.Plant.PlantPosition.PlantingRow!.RowName,
                            cp.Plant.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    CareTaskTargetScope.Plant when task.TargetPlantId.HasValue => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(p => p.Id == task.TargetPlantId.Value)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowName = p.PlantPosition.PlantingRow!.RowName,
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    CareTaskTargetScope.Row when task.TargetRowId.HasValue => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(p => p.LifecycleStatus == PlantLifecycleStatus.Active
                            && p.PlantPosition!.PlantingRowId == task.TargetRowId.Value)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowName = p.PlantPosition.PlantingRow!.RowName,
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    CareTaskTargetScope.Zone when task.TargetZoneId.HasValue => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(p => p.LifecycleStatus == PlantLifecycleStatus.Active
                            && p.PlantPosition!.PlantingRow!.ZoneId == task.TargetZoneId.Value)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowName = p.PlantPosition.PlantingRow!.RowName,
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    _ => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(_ => false)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowName = p.PlantPosition.PlantingRow!.RowName,
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        })
                };

                var totalCount = await plantRowsQuery.CountAsync(innerCt);

                if (offset >= totalCount)
                {
                    return Result.Success(new PaginatedList<WorkerTargetPlantItemResponse>(
                        [], totalCount, pageNumber, pageSize));
                }

                var rawRows = await plantRowsQuery
                    .OrderBy(x => x.PlantId)
                    .Skip(offset)
                    .Take(pageSize)
                    .ToListAsync(innerCt);

                var items = rawRows
                    .Select(x => new WorkerTargetPlantItemResponse(
                        x.PlantId,
                        x.PositionCode.ToString(CultureInfo.InvariantCulture),
                        x.RowName,
                        x.ZoneName))
                    .ToList();

                return Result.Success(new PaginatedList<WorkerTargetPlantItemResponse>(items, totalCount, pageNumber, pageSize));
            },
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>> GetCompletionHistoryAsync(
        WorkerTaskActorContext actor,
        long pageNumber,
        int pageSize,
        string? historyRowVersion,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            historyRowVersion,
            async (taskRowVersionBase64, head, innerCt) =>
            {
                var rangeResult = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(
                    head.HistoryCount,
                    pageNumber,
                    pageSize);
                if (rangeResult.IsFailure)
                {
                    return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>(
                        rangeResult.Error);
                }

                var range = rangeResult.Value;
                if (range.IsEmpty)
                {
                    var emptyList = new WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>(
                        [],
                        head.HistoryCount,
                        pageNumber,
                        pageSize);
                    return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
                        emptyList,
                        taskRowVersionBase64));
                }

                var datasetId = head.ActiveDatasetId!.Value;
                var expectedCount = checked(range.EndOrdinal - range.StartOrdinal + 1L);

                var rows = await context.CareTaskCompletionProjectionRecords
                    .AsNoTracking()
                    .Where(r => r.DatasetId == datasetId
                        && r.RecordKind == CompletionRecordKind.History
                        && r.RecordOrdinal >= range.StartOrdinal
                        && r.RecordOrdinal <= range.EndOrdinal)
                    .OrderByDescending(r => r.RecordOrdinal)
                    .Select(r => new WorkerCompletionHistoryItemResponse(
                        r.RecordOrdinal,
                        r.CompletedAt,
                        r.CompletedByWorkerId,
                        r.ReworkRequestedAt,
                        r.PhotoCount,
                        new WorkerCompletionTextDescriptorResponse(r.CompletionNotesIsNull, r.CompletionNotesChunkCount),
                        new WorkerCompletionTextDescriptorResponse(r.ReworkReasonIsNull, r.ReworkReasonChunkCount)))
                    .ToListAsync(innerCt);

                var countCheck = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
                    expectedCount,
                    rows.Count,
                    head.HistoryCount);
                if (countCheck.IsFailure)
                {
                    return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>(
                        countCheck.Error);
                }

                var paged = new WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>(
                    rows,
                    head.HistoryCount,
                    pageNumber,
                    pageSize);
                return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
                    paged,
                    taskRowVersionBase64));
            },
            ct,
            emptyPayload: () =>
            {
                var range = WorkerCompletionOrdinalRangeCalculator.CalculateDescendingRange(0, pageNumber, pageSize);
                return range.IsFailure
                    ? Result.Failure<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(range.Error)
                    : Result.Success(new WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>([], 0, pageNumber, pageSize));
            });

    public Task<Result<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>>> GetCurrentCompletionAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            requestedHistoryRowVersion: null,
            async (taskRowVersionBase64, head, innerCt) =>
            {
                if (!head.HasCurrent)
                {
                    return Result.Success(new WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>(
                        null,
                        taskRowVersionBase64));
                }

                var datasetId = head.ActiveDatasetId!.Value;
                var current = await context.CareTaskCompletionProjectionRecords
                    .AsNoTracking()
                    .Where(r => r.DatasetId == datasetId
                        && r.RecordOrdinal == CareTaskCompletionProjectionRecord.CurrentRecordOrdinal
                        && r.RecordKind == CompletionRecordKind.Current)
                    .Select(r => new WorkerCurrentCompletionResponse(
                        r.CompletedAt,
                        r.CompletedByWorkerId,
                        r.PhotoCount,
                        new WorkerCompletionTextDescriptorResponse(r.CompletionNotesIsNull, r.CompletionNotesChunkCount),
                        new WorkerCompletionTextDescriptorResponse(r.ReworkReasonIsNull, r.ReworkReasonChunkCount)))
                    .SingleOrDefaultAsync(innerCt);

                if (current is null)
                {
                    return Result.Failure<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>>(
                        WorkerPortalErrors.ProjectionUnavailable);
                }

                return Result.Success(new WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>(
                    current,
                    taskRowVersionBase64));
            },
            ct,
            emptyPayload: static () => Result.Success<WorkerCurrentCompletionResponse?>(null));

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> GetCurrentCompletionPhotosAsync(
        WorkerTaskActorContext actor,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            historyRowVersion,
            (taskRowVersionBase64, head, innerCt) =>
                ReadPhotosForOrdinalAsync(
                    actor.TaskId,
                    head,
                    CareTaskCompletionProjectionRecord.CurrentRecordOrdinal,
                    isCurrentRecord: true,
                    pageNumber,
                    pageSize,
                    taskRowVersionBase64,
                    innerCt),
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> GetCurrentCompletionTextChunksAsync(
        WorkerTaskActorContext actor,
        string field,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            historyRowVersion,
            (taskRowVersionBase64, head, innerCt) =>
                ReadTextChunksForOrdinalAsync(
                    head,
                    CareTaskCompletionProjectionRecord.CurrentRecordOrdinal,
                    isCurrentRecord: true,
                    field,
                    pageNumber,
                    pageSize,
                    taskRowVersionBase64,
                    innerCt),
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> GetHistoryCompletionPhotosAsync(
        WorkerTaskActorContext actor,
        long historyOrdinal,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            historyRowVersion,
            (taskRowVersionBase64, head, innerCt) =>
                ReadPhotosForOrdinalAsync(
                    actor.TaskId,
                    head,
                    historyOrdinal,
                    isCurrentRecord: false,
                    pageNumber,
                    pageSize,
                    taskRowVersionBase64,
                    innerCt),
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> GetHistoryCompletionTextChunksAsync(
        WorkerTaskActorContext actor,
        long historyOrdinal,
        string field,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            historyRowVersion,
            (taskRowVersionBase64, head, innerCt) =>
                ReadTextChunksForOrdinalAsync(
                    head,
                    historyOrdinal,
                    isCurrentRecord: false,
                    field,
                    pageNumber,
                    pageSize,
                    taskRowVersionBase64,
                    innerCt),
            ct);

    private async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> ReadPhotosForOrdinalAsync(
        Guid taskId,
        CareTaskCompletionProjectionHead head,
        long recordOrdinal,
        bool isCurrentRecord,
        long pageNumber,
        int pageSize,
        string taskRowVersionBase64,
        CancellationToken ct)
    {
        if (isCurrentRecord)
        {
            if (!head.HasCurrent)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                    WorkerPortalErrors.CompletionRecordNotFound);
            }
        }
        else
        {
            var avail = WorkerCompletionProjectionReadValidator.ResolveHistoryOrdinalAvailability(head, recordOrdinal);
            if (avail.IsFailure)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                    avail.Error);
            }
        }

        var datasetId = head.ActiveDatasetId!.Value;
        var expectedKind = isCurrentRecord ? CompletionRecordKind.Current : CompletionRecordKind.History;

        var record = await context.CareTaskCompletionProjectionRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.DatasetId == datasetId && r.RecordOrdinal == recordOrdinal && r.RecordKind == expectedKind,
                ct);
        if (record is null)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                WorkerPortalErrors.ProjectionUnavailable);
        }

        long totalPhotos = record.PhotoCount;
        var rangeResult = WorkerCompletionOrdinalRangeCalculator.CalculateAscendingRange(totalPhotos, pageNumber, pageSize);
        if (rangeResult.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                rangeResult.Error);
        }

        var range = rangeResult.Value;
        if (range.IsEmpty)
        {
            var emptyList = new WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>(
                [],
                totalPhotos,
                pageNumber,
                pageSize);
            return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>(
                emptyList,
                taskRowVersionBase64));
        }

        var expectedCount = checked(range.EndOrdinal - range.StartOrdinal + 1L);

        var joinedRows = await context.CareTaskCompletionProjectionPhotos
            .AsNoTracking()
            .Where(p => p.DatasetId == datasetId
                && p.RecordOrdinal == recordOrdinal
                && p.PhotoOrdinal >= range.StartOrdinal
                && p.PhotoOrdinal <= range.EndOrdinal)
            .Join(
                context.Set<Attachment>().AsNoTracking(),
                p => p.AttachmentId,
                a => a.Id,
                (p, a) => new
                {
                    p.PhotoOrdinal,
                    a.Id,
                    a.FileName,
                    a.ContentType,
                    a.FileSize,
                    a.UploadedAt
                })
            .OrderBy(x => x.PhotoOrdinal)
            .ToListAsync(ct);

        var countCheck = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
            expectedCount,
            joinedRows.Count,
            totalPhotos);
        if (countCheck.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                countCheck.Error);
        }

        var items = joinedRows
            .Select(x => new WorkerCompletionPhotoItemResponse(
                x.PhotoOrdinal,
                x.Id,
                x.FileName,
                x.ContentType,
                x.FileSize,
                x.UploadedAt,
                $"/api/worker-portal/tasks/{taskId}/photos/{x.Id}"))
            .ToList();

        var paged = new WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>(items, totalPhotos, pageNumber, pageSize);
        return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>(
            paged,
            taskRowVersionBase64));
    }

    private async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> ReadTextChunksForOrdinalAsync(
        CareTaskCompletionProjectionHead head,
        long recordOrdinal,
        bool isCurrentRecord,
        string field,
        long pageNumber,
        int pageSize,
        string taskRowVersionBase64,
        CancellationToken ct)
    {
        if (isCurrentRecord)
        {
            if (!head.HasCurrent)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                    WorkerPortalErrors.CompletionRecordNotFound);
            }
        }
        else
        {
            var avail = WorkerCompletionProjectionReadValidator.ResolveHistoryOrdinalAvailability(head, recordOrdinal);
            if (avail.IsFailure)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                    avail.Error);
            }
        }

        var datasetId = head.ActiveDatasetId!.Value;
        var expectedKind = isCurrentRecord ? CompletionRecordKind.Current : CompletionRecordKind.History;

        var record = await context.CareTaskCompletionProjectionRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.DatasetId == datasetId && r.RecordOrdinal == recordOrdinal && r.RecordKind == expectedKind,
                ct);
        if (record is null)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                WorkerPortalErrors.ProjectionUnavailable);
        }

        long totalChunks = field switch
        {
            "completionNotes" => record.CompletionNotesIsNull ? 0 : record.CompletionNotesChunkCount,
            "reworkReason" => record.ReworkReasonIsNull ? 0 : record.ReworkReasonChunkCount,
            _ => -1
        };
        if (totalChunks < 0)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                WorkerPortalErrors.ProjectionUnavailable);
        }

        var rangeResult = WorkerCompletionOrdinalRangeCalculator.CalculateAscendingRange(totalChunks, pageNumber, pageSize);
        if (rangeResult.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                rangeResult.Error);
        }

        var range = rangeResult.Value;
        if (range.IsEmpty)
        {
            var emptyList = new WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>(
                [],
                totalChunks,
                pageNumber,
                pageSize);
            return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>(
                emptyList,
                taskRowVersionBase64));
        }

        var expectedCount = checked(range.EndOrdinal - range.StartOrdinal + 1L);

        var rows = await context.CareTaskCompletionProjectionTextChunks
            .AsNoTracking()
            .Where(c => c.DatasetId == datasetId
                && c.RecordOrdinal == recordOrdinal
                && c.TextField == field
                && c.ChunkOrdinal >= range.StartOrdinal
                && c.ChunkOrdinal <= range.EndOrdinal)
            .OrderBy(c => c.ChunkOrdinal)
            .Select(c => new WorkerCompletionTextChunkResponse(c.ChunkOrdinal, c.Text))
            .ToListAsync(ct);

        var countCheck = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
            expectedCount,
            rows.Count,
            totalChunks);
        if (countCheck.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                countCheck.Error);
        }

        var paged = new WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>(rows, totalChunks, pageNumber, pageSize);
        return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>(
            paged,
            taskRowVersionBase64));
    }

    private Task<Result<WorkerCompletionReadResult<T>>> ExecuteProjectionReadAsync<T>(
        WorkerTaskActorContext actor,
        string? requestedHistoryRowVersion,
        Func<string, CareTaskCompletionProjectionHead, CancellationToken, Task<Result<WorkerCompletionReadResult<T>>>> callback,
        CancellationToken ct,
        Func<Result<T>>? emptyPayload = null)
        => ExecuteReadPinnedAsync(
            actor,
            async (_, task, innerCt) =>
            {
                var head = await context.CareTaskCompletionProjectionHeads
                    .AsNoTracking()
                    .SingleOrDefaultAsync(h => h.CareTaskId == actor.TaskId, innerCt);

                // A task that has never had a completion does not yet have a projection to validate.
                if (emptyPayload is not null
                    && head is null
                    && task.CompletionRevision == 0
                    && task.CompletionPayload is null
                    && task.CompletedAt is null
                    && !await context.CareTaskCompletionDatasets.AnyAsync(d => d.CareTaskId == task.Id, innerCt))
                {
                    var versionValidation = WorkerCompletionProjectionReadValidator.ValidateRowVersion(
                        task.RowVersion,
                        requestedHistoryRowVersion);
                    if (versionValidation.IsFailure)
                    {
                        return Result.Failure<WorkerCompletionReadResult<T>>(versionValidation.Error);
                    }

                    var payload = emptyPayload();
                    return payload.IsFailure
                        ? Result.Failure<WorkerCompletionReadResult<T>>(payload.Error)
                        : Result.Success(new WorkerCompletionReadResult<T>(
                            payload.Value,
                            RowVersionHelper.ToBase64(task.RowVersion)));
                }

                var validation = WorkerCompletionProjectionReadValidator.ValidateHead(
                    task.CompletionRevision,
                    task.RowVersion,
                    head,
                    requestedHistoryRowVersion);
                if (validation.IsFailure)
                {
                    return Result.Failure<WorkerCompletionReadResult<T>>(validation.Error);
                }

                var ownerId = await context.MemberOrchards.AsNoTracking()
                    .Where(orchard => orchard.Id == task.MemberOrchardId)
                    .Select(orchard => orchard.OwnerId)
                    .SingleOrDefaultAsync(innerCt);
                var datasetId = head!.ActiveDatasetId!.Value;
                if (!await WorkerCompletionPhotoEvidence.HasCompleteProjectionPhotosAsync(
                    context, task.Id, datasetId, task.CompletionRevision, CompletionDatasetState.Published, ownerId, innerCt,
                    expectedHeadMetadata: (head.HistoryCount, head.HasCurrent)))
                {
                    return Result.Failure<WorkerCompletionReadResult<T>>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var taskRowVersionBase64 = RowVersionHelper.ToBase64(task.RowVersion);
                return await callback(taskRowVersionBase64, head, innerCt);
            },
            ct);

    private Task<Result<T>> ExecuteReadPinnedAsync<T>(
        WorkerTaskActorContext actor,
        Func<WorkerTaskSecurityState, CareTask, CancellationToken, Task<Result<T>>> callback,
        CancellationToken ct)
        => lockCoordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, actor.TaskId)],
            async innerCt =>
            {
                var now = timeProvider.GetUtcNow();
                var securityRoot = await context.WorkerSecurityRoots
                    .AsNoTracking()
                    .SingleOrDefaultAsync(innerCt);

                var securityState = await context.WorkerTaskSecurityStates
                    .AsNoTracking()
                    .SingleOrDefaultAsync(s => s.CareTaskId == actor.TaskId, innerCt);

                var session = await context.WorkerPortalSessions
                    .AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == actor.SessionId, innerCt);

                if (securityRoot is null
                    || securityState is null
                    || securityState.IsClosed
                    || securityState.InvitationGeneration != actor.Generation
                    || !string.Equals(securityState.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
                    || session is null
                    || session.CareTaskId != actor.TaskId
                    || session.Purpose != WorkerPortalPurpose.WorkerTask
                    || session.WorkerId != actor.WorkerId
                    || session.InvitationGeneration != actor.Generation
                    || !string.Equals(session.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
                    || session.State != WorkerSessionState.Active
                    || session.ExpiresAt <= now)
                {
                    return Result.Failure<T>(WorkerPortalErrors.CredentialRejected);
                }

                var isMember = await context.CareTaskWorkers
                    .AsNoTracking()
                    .AnyAsync(cw => cw.CareTaskId == actor.TaskId && cw.WorkerId == actor.WorkerId, innerCt);
                if (!isMember)
                {
                    return Result.Failure<T>(WorkerPortalErrors.CredentialRejected);
                }

                var task = await context.CareTasks
                    .AsNoTracking()
                    .SingleOrDefaultAsync(t => t.Id == actor.TaskId, innerCt);
                if (task is null)
                {
                    return Result.Failure<T>(CareTaskErrors.NotFound(actor.TaskId));
                }

                if (task.ExecutionMethod != CareTaskExecutionMethod.Worker
                    || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
                {
                    return Result.Failure<T>(WorkerPortalErrors.CredentialRejected);
                }

                return await callback(securityState, task, innerCt);
            },
            ct);
}
