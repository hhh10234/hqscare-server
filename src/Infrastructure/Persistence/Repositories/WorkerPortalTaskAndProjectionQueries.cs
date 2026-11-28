using System.Globalization;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Configurations;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class WorkerPortalTaskAndProjectionQueries(
    ApplicationDbContext context,
    WorkerPortalLockCoordinator lockCoordinator,
    TimeProvider timeProvider) : IWorkerPortalTaskQueries, IWorkerCompletionProjectionQueries
{
    public Task<Result<WorkerTaskDetailDto>> GetTaskDetailAsync(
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
                        RowCode = t.TargetRow != null
                            ? EF.Property<string>(t.TargetRow, LegacyCatalogCodeConfiguration.RowCode)
                            : t.TargetPlant != null && t.TargetPlant.PlantPosition != null && t.TargetPlant.PlantPosition.PlantingRow != null
                                ? EF.Property<string>(t.TargetPlant.PlantPosition.PlantingRow, LegacyCatalogCodeConfiguration.RowCode)
                                : null,
                        PlantId = t.TargetPlantId,
                        PositionCode = t.TargetPlant != null && t.TargetPlant.PlantPosition != null
                            ? (int?)t.TargetPlant.PlantPosition.PositionCode
                            : null
                    })
                    .SingleOrDefaultAsync(innerCt);

                if (detailData is null)
                {
                    return Result.Failure<WorkerTaskDetailDto>(CareTaskErrors.NotFound(actor.TaskId));
                }

                var target = new WorkerTaskTargetDto(
                    detailData.TargetScope.ToString(),
                    detailData.ZoneId,
                    detailData.ZoneName,
                    detailData.TargetScope is CareTaskTargetScope.Row or CareTaskTargetScope.Plant ? detailData.RowId : null,
                    detailData.TargetScope is CareTaskTargetScope.Row or CareTaskTargetScope.Plant ? detailData.RowCode : null,
                    detailData.TargetScope == CareTaskTargetScope.Plant ? detailData.PlantId : null,
                    detailData.TargetScope == CareTaskTargetScope.Plant && detailData.PositionCode.HasValue
                        ? detailData.PositionCode.Value.ToString(CultureInfo.InvariantCulture)
                        : null);

                return Result.Success(new WorkerTaskDetailDto(
                    detailData.Id,
                    detailData.TaskType.ToString(),
                    detailData.Status.ToString(),
                    detailData.ExecutionDate,
                    detailData.StartedAt,
                    detailData.WorkInstructions,
                    detailData.Notes,
                    detailData.ReworkReason,
                    RowVersionHelper.ToBase64(detailData.RowVersion),
                    target));
            },
            ct);

    public Task<Result<PaginatedList<WorkerProgressUpdateItemDto>>> GetProgressUpdatesAsync(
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
                    return Result.Success(new PaginatedList<WorkerProgressUpdateItemDto>(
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
                    .Select(r => new WorkerProgressUpdateItemDto(
                        r.Id,
                        r.Note,
                        r.IssueFlag.ToString(),
                        r.UpdateTime))
                    .ToList();

                return Result.Success(new PaginatedList<WorkerProgressUpdateItemDto>(items, totalCount, pageNumber, pageSize));
            },
            ct);

    public Task<Result<PaginatedList<WorkerResourceItemDto>>> GetResourcesAsync(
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
                    return Result.Success(new PaginatedList<WorkerResourceItemDto>(
                        [], totalCount, pageNumber, pageSize));
                }

                var items = await query
                    .OrderBy(r => r.InventoryItemId)
                    .Skip(offset)
                    .Take(pageSize)
                    .Select(r => new WorkerResourceItemDto(
                        r.InventoryItemId,
                        r.InventoryItem!.ItemName,
                        r.InventoryItem.StockUnit!.Name,
                        r.PlannedQuantity))
                    .ToListAsync(innerCt);

                return Result.Success(new PaginatedList<WorkerResourceItemDto>(items, totalCount, pageNumber, pageSize));
            },
            ct);

    public Task<Result<PaginatedList<WorkerTargetPlantItemDto>>> GetTargetPlantsAsync(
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
                            RowCode = EF.Property<string>(cp.Plant.PlantPosition.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode),
                            cp.Plant.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    CareTaskTargetScope.Plant when task.TargetPlantId.HasValue => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(p => p.Id == task.TargetPlantId.Value)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowCode = EF.Property<string>(p.PlantPosition.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode),
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    CareTaskTargetScope.Row when task.TargetRowId.HasValue => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(p => p.PlantPosition!.PlantingRowId == task.TargetRowId.Value)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowCode = EF.Property<string>(p.PlantPosition.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode),
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    CareTaskTargetScope.Zone when task.TargetZoneId.HasValue => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(p => p.PlantPosition!.PlantingRow!.ZoneId == task.TargetZoneId.Value)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowCode = EF.Property<string>(p.PlantPosition.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode),
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        }),
                    _ => context.Set<Plant>()
                        .AsNoTracking()
                        .Where(_ => false)
                        .Select(p => new
                        {
                            PlantId = p.Id,
                            p.PlantPosition!.PositionCode,
                            RowCode = EF.Property<string>(p.PlantPosition.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode),
                            p.PlantPosition.PlantingRow!.Zone!.ZoneName
                        })
                };

                var totalCount = await plantRowsQuery.CountAsync(innerCt);

                if (offset >= totalCount)
                {
                    return Result.Success(new PaginatedList<WorkerTargetPlantItemDto>(
                        [], totalCount, pageNumber, pageSize));
                }

                var rawRows = await plantRowsQuery
                    .OrderBy(x => x.PlantId)
                    .Skip(offset)
                    .Take(pageSize)
                    .ToListAsync(innerCt);

                var items = rawRows
                    .Select(x => new WorkerTargetPlantItemDto(
                        x.PlantId,
                        x.PositionCode.ToString(CultureInfo.InvariantCulture),
                        x.RowCode,
                        x.ZoneName))
                    .ToList();

                return Result.Success(new PaginatedList<WorkerTargetPlantItemDto>(items, totalCount, pageNumber, pageSize));
            },
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>> GetCompletionHistoryAsync(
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
                    return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>(
                        rangeResult.Error);
                }

                var range = rangeResult.Value;
                if (range.IsEmpty)
                {
                    var emptyList = new WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>(
                        [],
                        head.HistoryCount,
                        pageNumber,
                        pageSize);
                    return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>(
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
                    .Select(r => new WorkerCompletionHistoryItemDto(
                        r.RecordOrdinal,
                        r.CompletedAt,
                        r.CompletedByWorkerId,
                        r.ReworkRequestedAt,
                        r.PhotoCount,
                        new WorkerCompletionTextDescriptorDto(r.CompletionNotesIsNull, r.CompletionNotesChunkCount),
                        new WorkerCompletionTextDescriptorDto(r.ReworkReasonIsNull, r.ReworkReasonChunkCount)))
                    .ToListAsync(innerCt);

                var countCheck = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
                    expectedCount,
                    rows.Count,
                    head.HistoryCount);
                if (countCheck.IsFailure)
                {
                    return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>(
                        countCheck.Error);
                }

                var paged = new WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>(
                    rows,
                    head.HistoryCount,
                    pageNumber,
                    pageSize);
                return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>(
                    paged,
                    taskRowVersionBase64));
            },
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>> GetCurrentCompletionAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default)
        => ExecuteProjectionReadAsync(
            actor,
            requestedHistoryRowVersion: null,
            async (taskRowVersionBase64, head, innerCt) =>
            {
                if (!head.HasCurrent)
                {
                    return Result.Success(new WorkerCompletionReadResult<WorkerCurrentCompletionDto?>(
                        null,
                        taskRowVersionBase64));
                }

                var datasetId = head.ActiveDatasetId!.Value;
                var current = await context.CareTaskCompletionProjectionRecords
                    .AsNoTracking()
                    .Where(r => r.DatasetId == datasetId
                        && r.RecordOrdinal == CareTaskCompletionProjectionRecord.CurrentRecordOrdinal
                        && r.RecordKind == CompletionRecordKind.Current)
                    .Select(r => new WorkerCurrentCompletionDto(
                        r.CompletedAt,
                        r.CompletedByWorkerId,
                        r.PhotoCount,
                        new WorkerCompletionTextDescriptorDto(r.CompletionNotesIsNull, r.CompletionNotesChunkCount),
                        new WorkerCompletionTextDescriptorDto(r.ReworkReasonIsNull, r.ReworkReasonChunkCount)))
                    .SingleOrDefaultAsync(innerCt);

                if (current is null)
                {
                    return Result.Failure<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>(
                        WorkerPortalErrors.ProjectionUnavailable);
                }

                return Result.Success(new WorkerCompletionReadResult<WorkerCurrentCompletionDto?>(
                    current,
                    taskRowVersionBase64));
            },
            ct);

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>> GetCurrentCompletionPhotosAsync(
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

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>> GetCurrentCompletionTextChunksAsync(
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

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>> GetHistoryCompletionPhotosAsync(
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

    public Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>> GetHistoryCompletionTextChunksAsync(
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

    private async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>> ReadPhotosForOrdinalAsync(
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
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>(
                    WorkerPortalErrors.CompletionRecordNotFound);
            }
        }
        else
        {
            var avail = WorkerCompletionProjectionReadValidator.ResolveHistoryOrdinalAvailability(head, recordOrdinal);
            if (avail.IsFailure)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>(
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
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>(
                WorkerPortalErrors.ProjectionUnavailable);
        }

        long totalPhotos = record.PhotoCount;
        var rangeResult = WorkerCompletionOrdinalRangeCalculator.CalculateAscendingRange(totalPhotos, pageNumber, pageSize);
        if (rangeResult.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>(
                rangeResult.Error);
        }

        var range = rangeResult.Value;
        if (range.IsEmpty)
        {
            var emptyList = new WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>(
                [],
                totalPhotos,
                pageNumber,
                pageSize);
            return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>(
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
                    a.UploadedAt,
                    p.ProvenanceKind,
                    p.SourceWorkerSessionId,
                    p.SourceOwnerUserId
                })
            .OrderBy(x => x.PhotoOrdinal)
            .ToListAsync(ct);

        var countCheck = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
            expectedCount,
            joinedRows.Count,
            totalPhotos);
        if (countCheck.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>(
                countCheck.Error);
        }

        foreach (var row in joinedRows)
        {
            var validProvenance = row.ProvenanceKind switch
            {
                CompletionPhotoProvenanceKind.WorkerSession =>
                    row.SourceWorkerSessionId is not null
                    && row.SourceWorkerSessionId != Guid.Empty
                    && row.SourceOwnerUserId is null,
                CompletionPhotoProvenanceKind.OwnerOrigin =>
                    row.SourceOwnerUserId is not null
                    && row.SourceOwnerUserId != Guid.Empty
                    && row.SourceWorkerSessionId is null,
                _ => false
            };

            if (!validProvenance)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>(
                    WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        var items = joinedRows
            .Select(x => new WorkerCompletionPhotoItemDto(
                x.PhotoOrdinal,
                x.Id,
                x.FileName,
                x.ContentType,
                x.FileSize,
                x.UploadedAt,
                $"/api/worker-portal/tasks/{taskId}/photos/{x.Id}"))
            .ToList();

        var paged = new WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>(items, totalPhotos, pageNumber, pageSize);
        return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>(
            paged,
            taskRowVersionBase64));
    }

    private async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>> ReadTextChunksForOrdinalAsync(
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
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
                    WorkerPortalErrors.CompletionRecordNotFound);
            }
        }
        else
        {
            var avail = WorkerCompletionProjectionReadValidator.ResolveHistoryOrdinalAvailability(head, recordOrdinal);
            if (avail.IsFailure)
            {
                return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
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
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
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
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
                WorkerPortalErrors.ProjectionUnavailable);
        }

        var rangeResult = WorkerCompletionOrdinalRangeCalculator.CalculateAscendingRange(totalChunks, pageNumber, pageSize);
        if (rangeResult.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
                rangeResult.Error);
        }

        var range = rangeResult.Value;
        if (range.IsEmpty)
        {
            var emptyList = new WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>(
                [],
                totalChunks,
                pageNumber,
                pageSize);
            return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>(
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
            .Select(c => new WorkerCompletionTextChunkDto(c.ChunkOrdinal, c.Text))
            .ToListAsync(ct);

        var countCheck = WorkerCompletionProjectionReadValidator.ValidateRowCountIntegrity(
            expectedCount,
            rows.Count,
            totalChunks);
        if (countCheck.IsFailure)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
                countCheck.Error);
        }

        var paged = new WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>(rows, totalChunks, pageNumber, pageSize);
        return Result.Success(new WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>(
            paged,
            taskRowVersionBase64));
    }

    private Task<Result<WorkerCompletionReadResult<T>>> ExecuteProjectionReadAsync<T>(
        WorkerTaskActorContext actor,
        string? requestedHistoryRowVersion,
        Func<string, CareTaskCompletionProjectionHead, CancellationToken, Task<Result<WorkerCompletionReadResult<T>>>> callback,
        CancellationToken ct)
        => ExecuteReadPinnedAsync(
            actor,
            async (_, task, innerCt) =>
            {
                var head = await context.CareTaskCompletionProjectionHeads
                    .AsNoTracking()
                    .SingleOrDefaultAsync(h => h.CareTaskId == actor.TaskId, innerCt);

                var validation = WorkerCompletionProjectionReadValidator.ValidateHead(
                    task.CompletionRevision,
                    task.RowVersion,
                    head,
                    requestedHistoryRowVersion);
                if (validation.IsFailure)
                {
                    return Result.Failure<WorkerCompletionReadResult<T>>(validation.Error);
                }

                var taskRowVersionBase64 = RowVersionHelper.ToBase64(task.RowVersion);
                return await callback(taskRowVersionBase64, head!, innerCt);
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
