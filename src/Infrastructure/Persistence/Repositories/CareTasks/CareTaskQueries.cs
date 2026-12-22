using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareTaskQueries(ApplicationDbContext context) : ICareTaskQueries
{
    public async Task<PaginatedList<CareTaskSummaryResponse>> GetPagedAsync(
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
        var baseQuery = context.CareTasks
            .AsNoTracking()
            .Where(t => t.MemberOrchardId == memberOrchardId);

        if (status.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.Status == status.Value);
        }

        if (taskType.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.TaskType == taskType.Value);
        }

        if (zoneId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.TargetZoneId == zoneId.Value);
        }

        if (cropSeasonId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.CropSeasonId == cropSeasonId.Value);
        }

        if (fromDate.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.ExecutionDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.ExecutionDate <= toDate.Value);
        }

        if (isOverdueOnly)
        {
            baseQuery = baseQuery.Where(t => t.ExecutionDate < todayInVietnam &&
                (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress));
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var reschedules = context.CarePlanAdjustments.AsNoTracking().CurrentApprovedReschedules();
        var items = await baseQuery
            .OrderBy(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new CareTaskSummaryResponse
            {
                Id = t.Id,
                TaskType = t.TaskType,
                Status = t.Status,
                TargetScope = t.TargetScope,
                TargetDescription = t.TargetScope == null
                    ? null
                    : t.TargetScope == CareTaskTargetScope.Zone
                        ? (t.TargetZone != null ? t.TargetZone.ZoneName : "Zone")
                        : t.TargetScope == CareTaskTargetScope.Row
                            ? (t.TargetRow != null ? t.TargetRow.RowName : "Row")
                            : t.TargetScope == CareTaskTargetScope.Plant
                                ? (t.TargetPlant != null ? "Plant " + t.TargetPlantId : "Plant")
                                : "Specific Plants",
                ExecutionDate = t.ExecutionDate,
                ExecutionMethod = t.ExecutionMethod,
                CareActionName = t.ExpectedCare != null && t.ExpectedCare.CareAction != null
                    ? t.ExpectedCare.CareAction.CareType : null,
                CanSchedule = t.Status == CareTaskStatus.PendingScheduling
                    && t.IsPlanGenerated
                    && t.ExpectedCare != null
                    && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    && t.ExpectedCare.EnforcementLevel == CareEnforcementLevel.Mandatory
                    && t.ExpectedCare.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                    && t.ExpectedCare.VerifiedCareTaskId == null
                    && (t.ExpectedCare.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                        || reschedules.Any(a => a.SeasonalCarePlan!.CropSeasonId == t.CropSeasonId
                            && a.TargetCropSeasonStageId == t.ExpectedCare.CropSeasonStageId
                            && a.CareActionId == t.ExpectedCare.CareActionId
                            && a.AppliedExpectedDate == t.ExpectedCare.ExpectedDate))
                    && t.CropSeason != null
                    && t.CropSeason.Status == CropSeasonStatus.Active
                    && t.CropSeason.Zone != null
                    && t.CropSeason.Zone.MemberOrchardId == t.MemberOrchardId
                    && t.CropSeasonStage != null
                    && t.CropSeasonStage.Status == CropSeasonStageStatus.Active
                    && t.CropSeasonStage.CropSeasonId == t.CropSeasonId
                    && t.CropSeasonStage.Id == t.ExpectedCare.CropSeasonStageId,
                ExpectedCareId = t.ExpectedCareId,
                ExpectedCareOccurrenceNumber = t.ExpectedCareOccurrenceNumber,
                ExpectedDate = t.ExpectedCare != null && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    ? t.ExpectedCare.ExpectedDate : null,
                DueWindowStart = t.ExpectedCare != null && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    ? t.ExpectedCare.DueWindowStart : null,
                DueWindowEnd = t.ExpectedCare != null && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    ? t.ExpectedCare.DueWindowEnd : null,
                IsOverdue = t.ExecutionDate < todayInVietnam &&
                    (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress),
                CropSeasonName = t.CropSeason != null ? t.CropSeason.SeasonName : null,
                CropSeasonStageName = t.CropSeasonStage != null ? t.CropSeasonStage.StageName : null,
                PlannedResourceCount = t.Resources.Count,
                RowVersion = Convert.ToBase64String(t.RowVersion)
            })
            .ToListAsync(ct);

        return new PaginatedList<CareTaskSummaryResponse>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<PaginatedList<CareTaskProgressUpdateResponse>?> GetProgressUpdatesAsync(
        Guid id, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        // Keep the owner predicate, count and bounded page in one statement, including empty pages.
        var page = await context.CareTasks.AsNoTracking().AsSingleQuery()
            .Where(t => t.Id == id && t.MemberOrchard != null && t.MemberOrchard.OwnerId == ownerId)
            .Select(t => new
            {
                Total = t.ProgressUpdates.Count,
                Items = t.ProgressUpdates
                    .OrderByDescending(p => p.UpdateTime)
                    .ThenBy(p => p.Id)
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .Select(p => new
                    {
                        p.Id,
                        WorkerName = p.Worker != null && p.Worker.MemberOrchardId == t.MemberOrchardId
                            ? p.Worker.Name : null,
                        p.Note,
                        p.IssueFlag,
                        p.UpdateTime
                    }).ToList()
            })
            .SingleOrDefaultAsync(ct);
        if (page is null)
        {
            return null;
        }

        var items = page.Items.Select(p => new CareTaskProgressUpdateResponse(
            p.Id, p.WorkerName, p.Note, p.IssueFlag.ToString(), p.UpdateTime)).ToList();
        return new PaginatedList<CareTaskProgressUpdateResponse>(items, page.Total, pageNumber, pageSize);
    }

    public async Task<CareTaskDetailResponse?> GetByIdAsync(
        Guid id,
        Guid ownerId,
        DateOnly todayInVietnam,
        CancellationToken ct = default)
    {
        var reschedules = context.CarePlanAdjustments.AsNoTracking().CurrentApprovedReschedules();
        var taskData = await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == id && t.MemberOrchard != null && t.MemberOrchard.OwnerId == ownerId)
            .Select(t => new
            {
                t.Id,
                t.MemberOrchardId,
                t.TaskType,
                t.Status,
                t.TargetScope,
                t.TargetZoneId,
                t.TargetRowId,
                t.TargetPlantId,
                SpecificPlantIds = t.TargetPlants.Select(p => p.PlantId).ToList(),
                t.ExecutionDate,
                t.ExecutionMethod,
                CareActionName = t.ExpectedCare != null && t.ExpectedCare.CareAction != null
                    ? t.ExpectedCare.CareAction.CareType : null,
                CanSchedule = t.Status == CareTaskStatus.PendingScheduling
                    && t.IsPlanGenerated
                    && t.ExpectedCare != null
                    && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    && t.ExpectedCare.EnforcementLevel == CareEnforcementLevel.Mandatory
                    && t.ExpectedCare.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                    && t.ExpectedCare.VerifiedCareTaskId == null
                    && (t.ExpectedCare.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                        || reschedules.Any(a => a.SeasonalCarePlan!.CropSeasonId == t.CropSeasonId
                            && a.TargetCropSeasonStageId == t.ExpectedCare.CropSeasonStageId
                            && a.CareActionId == t.ExpectedCare.CareActionId
                            && a.AppliedExpectedDate == t.ExpectedCare.ExpectedDate))
                    && t.CropSeason != null
                    && t.CropSeason.Status == CropSeasonStatus.Active
                    && t.CropSeason.Zone != null
                    && t.CropSeason.Zone.MemberOrchardId == t.MemberOrchardId
                    && t.CropSeasonStage != null
                    && t.CropSeasonStage.Status == CropSeasonStageStatus.Active
                    && t.CropSeasonStage.CropSeasonId == t.CropSeasonId
                    && t.CropSeasonStage.Id == t.ExpectedCare.CropSeasonStageId,
                t.WorkInstructions,
                t.Notes,
                t.CropSeasonId,
                t.CropSeasonStageId,
                t.ExpectedCareId,
                t.ExpectedCareOccurrenceNumber,
                ExpectedDate = t.ExpectedCare != null && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    ? (DateOnly?)t.ExpectedCare.ExpectedDate : null,
                DueWindowStart = t.ExpectedCare != null && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    ? (DateOnly?)t.ExpectedCare.DueWindowStart : null,
                DueWindowEnd = t.ExpectedCare != null && t.ExpectedCareOccurrenceNumber == t.ExpectedCare.OccurrenceNumber
                    ? (DateOnly?)t.ExpectedCare.DueWindowEnd : null,
                t.FindingId,
                t.ChosenTreatment,
                t.CycleIntervalDays,
                Resources = t.Resources.Select(r => new ResourceResponse
                {
                    InventoryItemId = r.InventoryItemId,
                    InventoryItemName = r.InventoryItem != null ? r.InventoryItem.ItemName : string.Empty,
                    ItemType = r.InventoryItem != null ? r.InventoryItem.ItemType : InventoryItemType.ConsumableMaterial,
                    UnitName = r.InventoryItem != null && r.InventoryItem.StockUnit != null ? r.InventoryItem.StockUnit.Name : string.Empty,
                    PlannedQuantity = r.PlannedQuantity,
                    ReservedQuantity = r.ReservedQuantity,
                    IsShortage = r.InventoryItem != null && (
                        r.InventoryItem.ItemType == InventoryItemType.ReusableTool
                            ? r.PlannedQuantity > r.ReservedQuantity
                            : (r.InventoryItem.ReservedQuantity - r.InventoryItem.OnHandQuantity) > 0m),
                    ShortageQuantity = r.InventoryItem != null
                        ? (r.InventoryItem.ItemType == InventoryItemType.ReusableTool
                            ? (r.PlannedQuantity > r.ReservedQuantity ? r.PlannedQuantity - r.ReservedQuantity : 0m)
                            : ((r.InventoryItem.ReservedQuantity - r.InventoryItem.OnHandQuantity) > 0m ? r.InventoryItem.ReservedQuantity - r.InventoryItem.OnHandQuantity : 0m))
                        : 0m
                }).ToList(),
                t.RowVersion,
                t.CompletionPayload
            })
            .FirstOrDefaultAsync(ct);

        if (taskData is null)
        {
            return null;
        }

        var payload = taskData.CompletionPayload;

        var currentPhotoIds = payload?.Current?.PhotoAttachmentIds ?? [];
        var historyPhotoIds = payload?.History.SelectMany(h => h.PhotoAttachmentIds) ?? [];
        var allPhotoIds = currentPhotoIds.Concat(historyPhotoIds).Distinct().ToList();

        Dictionary<Guid, (Guid? WorkerId, CareTaskPhotoAttachmentResponse Photo)> photoMap = [];
        if (allPhotoIds.Count > 0)
        {
            var submitted = WorkerCompletionPhotoEvidence.SubmittedWorkerPhotos(context, id);
            var photos =
                from a in context.Attachments.AsNoTracking()
                join proof in submitted on a.Id equals proof.AttachmentId into proofs
                from proof in proofs.DefaultIfEmpty()
                where a.EntityType == "CareTask" && a.EntityId == id && allPhotoIds.Contains(a.Id)
                    && a.FileType == FileType.Photo && a.DocumentKind == DocumentKind.CompletionPhoto
                    && ((a.ActorType == ActorType.User && a.UploadedBy == ownerId
                            && !context.WorkerPhotoBindings.Any(binding => binding.AttachmentId == a.Id))
                        || (a.ActorType == ActorType.WorkerToken && proof != null))
                select new
                {
                    WorkerId = (Guid?)proof.WorkerId,
                    Photo = new CareTaskPhotoAttachmentResponse
                    {
                        PhotoId = a.Id,
                        FileName = a.FileName,
                        ContentType = a.ContentType,
                        FileSize = a.FileSize,
                        UploadedAt = a.UploadedAt,
                        DownloadUrl = $"/api/care-tasks/{id}/photos/{a.Id}"
                    }
                };
            photoMap = await photos.ToDictionaryAsync(p => p.Photo.PhotoId, p => (p.WorkerId, p.Photo), ct);
        }

        CareTaskCompletionRecordResponse? currentDto = null;
        if (payload?.Current is not null)
        {
            var cur = payload.Current;
            var curPhotos = cur.PhotoAttachmentIds
                .Where(photoId => photoMap.TryGetValue(photoId, out var entry) && entry.WorkerId == cur.CompletedByWorkerId)
                .Select(photoId => photoMap[photoId].Photo)
                .ToList();

            currentDto = new CareTaskCompletionRecordResponse
            {
                CompletedAt = cur.CompletedAt,
                CompletedByWorkerId = cur.CompletedByWorkerId,
                CompletionNotes = cur.CompletionNotes,
                Photos = curPhotos,
                ReworkReason = cur.ReworkReason,
                ReworkRequestedAt = cur.ReworkRequestedAt,
                ReworkRequestedByUserId = cur.ReworkRequestedByUserId
            };
        }

        var historyDtos = new List<CareTaskCompletionRecordResponse>();
        if (payload?.History is not null)
        {
            foreach (var hist in payload.History)
            {
                var histPhotos = hist.PhotoAttachmentIds
                    .Where(photoId => photoMap.TryGetValue(photoId, out var entry) && entry.WorkerId == hist.CompletedByWorkerId)
                    .Select(photoId => photoMap[photoId].Photo)
                    .ToList();

                historyDtos.Add(new CareTaskCompletionRecordResponse
                {
                    CompletedAt = hist.CompletedAt,
                    CompletedByWorkerId = hist.CompletedByWorkerId,
                    CompletionNotes = hist.CompletionNotes,
                    Photos = histPhotos,
                    ReworkReason = hist.ReworkReason,
                    ReworkRequestedAt = hist.ReworkRequestedAt,
                    ReworkRequestedByUserId = hist.ReworkRequestedByUserId
                });
            }
        }

        return new CareTaskDetailResponse
        {
            Id = taskData.Id,
            MemberOrchardId = taskData.MemberOrchardId,
            TaskType = taskData.TaskType,
            Status = taskData.Status,
            TargetScope = taskData.TargetScope,
            TargetZoneId = taskData.TargetZoneId,
            TargetRowId = taskData.TargetRowId,
            TargetPlantId = taskData.TargetPlantId,
            SpecificPlantIds = taskData.SpecificPlantIds,
            ExecutionDate = taskData.ExecutionDate,
            ExecutionMethod = taskData.ExecutionMethod,
            CanSchedule = taskData.CanSchedule,
            CareActionName = taskData.CareActionName,
            WorkInstructions = taskData.WorkInstructions,
            Notes = taskData.Notes,
            CropSeasonId = taskData.CropSeasonId,
            CropSeasonStageId = taskData.CropSeasonStageId,
            ExpectedCareId = taskData.ExpectedCareId,
            ExpectedCareOccurrenceNumber = taskData.ExpectedCareOccurrenceNumber,
            ExpectedDate = taskData.ExpectedDate,
            DueWindowStart = taskData.DueWindowStart,
            DueWindowEnd = taskData.DueWindowEnd,
            FindingId = taskData.FindingId,
            ChosenTreatment = taskData.ChosenTreatment,
            CycleIntervalDays = taskData.CycleIntervalDays,
            IsOverdue = taskData.ExecutionDate < todayInVietnam &&
                (taskData.Status == CareTaskStatus.Scheduled || taskData.Status == CareTaskStatus.InProgress),
            Resources = taskData.Resources,
            RowVersion = Convert.ToBase64String(taskData.RowVersion),
            CurrentCompletion = currentDto,
            CompletionHistory = historyDtos
        };
    }

    public async Task<TaskLaborCostResponse?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == taskId && t.MemberOrchardId == orchardId)
            .Select(t => new TaskLaborCostResponse(
                t.Id,
                t.TaskType,
                t.Status,
                t.ExecutionMethod,
                t.ExecutionDate,
                t.StartedAt,
                t.CompletedAt,
                t.VerifiedAt,
                t.AssignedWorkers
                    .OrderBy(w => w.JoinedAt)
                    .ThenBy(w => w.WorkerId)
                    .Select(w => new TaskLaborCostWorkerResponse(w.WorkerId, w.Worker!.Name, w.JoinedAt, w.CompletedAt))
                    .ToList(),
                t.TotalLaborCost,
                t.LaborCostNote,
                t.RowVersion))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<ExecutedCareTaskResponse>> GetExecutedPagedAsync(
        Guid orchardId,
        CareTaskStatus? status,
        bool? laborCostRecorded,
        DateOnly? fromDate,
        DateOnly? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.CareTasks
            .AsNoTracking()
            .Where(t => t.MemberOrchardId == orchardId
                        && (t.Status == CareTaskStatus.Completed || t.Status == CareTaskStatus.Verified));

        if (status.HasValue)
        {
            query = query.Where(t => t.Status == status.Value);
        }

        if (laborCostRecorded == true)
        {
            query = query.Where(t => t.TotalLaborCost != null);
        }
        else if (laborCostRecorded == false)
        {
            query = query.Where(t => t.TotalLaborCost == null);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(t => t.ExecutionDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(t => t.ExecutionDate <= toDate.Value);
        }

        var count = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(t => t.CompletedAt)
            .ThenByDescending(t => t.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(t => new ExecutedCareTaskResponse(
                t.Id,
                t.TaskType,
                t.Status,
                t.ExecutionMethod!.Value,
                t.TargetScope!.Value,
                t.ExecutionDate!.Value,
                t.CompletedAt,
                t.VerifiedAt,
                t.CropSeasonId,
                t.CropSeason != null ? t.CropSeason.SeasonName : null,
                t.TargetZone != null ? t.TargetZone.Id
                    : t.TargetRow != null ? t.TargetRow.ZoneId
                    : t.TargetPlant!.PlantPosition!.PlantingRow!.ZoneId,
                t.TargetZone != null ? t.TargetZone.ZoneName
                    : t.TargetRow != null ? t.TargetRow.Zone!.ZoneName
                    : t.TargetPlant!.PlantPosition!.PlantingRow!.Zone!.ZoneName,
                t.TargetRow != null ? t.TargetRow.Id
                    : t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PlantingRowId : (Guid?)null,
                t.TargetRow != null ? t.TargetRow.RowName
                    : t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PlantingRow!.RowName : null,
                t.TargetPlantId,
                t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PositionCode : (int?)null,
                t.TargetScope == CareTaskTargetScope.SpecificPlants ? t.TargetPlants.Count() : (int?)null,
                t.AssignedWorkers.Count(),
                t.TotalLaborCost))
            .ToListAsync(ct);

        return new PaginatedList<ExecutedCareTaskResponse>(items, count, pageNumber, pageSize);
    }
}
