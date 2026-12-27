using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class CropSeasonQueries(
    ApplicationDbContext context,
    CropSeasonFinancialCalculator financialCalculator,
    PhiAdjustmentDecisionReader phiDecisions) : ICropSeasonQueries
{
    public async Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default)
    {
        var reschedules = context.CarePlanAdjustments.AsNoTracking().CurrentApprovedReschedules();
        var pendingTasks = context.CareTasks.PlanGeneratedPendingTasks();
        var editableSeasons = context.WithoutLinkedRecords();
        return await context.CropSeasons
            .AsNoTracking()
            .AsSingleQuery()
            .Where(x => x.Id == id && x.Zone!.MemberOrchard!.OwnerId == ownerId)
            .Select(x => new CropSeasonDetailResponse
            {
                Id = x.Id,
                MemberOrchardId = x.Zone!.MemberOrchardId,
                ZoneId = x.ZoneId,
                ZoneName = x.Zone != null ? x.Zone.ZoneName : string.Empty,
                VarietyId = x.VarietyId,
                VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
                SeasonName = x.SeasonName,
                Status = x.Status.ToString(),
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                ExpectedYieldKg = x.ExpectedYieldKg,
                ExpectedHarvestFrom = x.ExpectedHarvestFrom,
                ExpectedHarvestTo = x.ExpectedHarvestTo,
                CurrentLifecycleStageId = x.CurrentLifecycleStageId,
                CurrentLifecycleStageName = x.CurrentLifecycleStage != null ? x.CurrentLifecycleStage.StageName : string.Empty,
                BaselineLifecycleId = x.BaselineLifecycleId,
                BaselineLifecycleVersion = x.BaselineLifecycle != null ? x.BaselineLifecycle.Version : 1,
                InitialSeasonalStageId = x.InitialSeasonalStageId,
                HasCarePlan = x.CarePlan != null,
                CanEditSetup = editableSeasons.Any(season => season.Id == x.Id),
                CanCancel = editableSeasons.Any(season => season.Id == x.Id),
                CanClose = x.Status == CropSeasonStatus.Active && !context.CareTasks.Any(task =>
                    task.CropSeasonId == x.Id
                    && task.Status != CareTaskStatus.Verified
                    && task.Status != CareTaskStatus.PendingScheduling
                    && !(task.Status == CareTaskStatus.Cancelled && task.CancellationReason != null
                        && task.CancellationReason.Trim() != string.Empty)),
                Stages = x.Stages.OrderBy(s => s.StageOrder).Select(s => new CropSeasonStageResponse
                {
                    StageId = s.Id,
                    StageName = s.StageName,
                    StageOrder = s.StageOrder,
                    Status = s.Status.ToString(),
                    StartDate = s.StartDate,
                    ExpectedReviewDate = s.ExpectedReviewDate,
                    ExpectedCares = s.ExpectedCares.Select(ec => new ExpectedCareResponse
                    {
                        ExpectedCareId = ec.Id,
                        CareActionId = ec.CareActionId,
                        CareType = ec.CareAction != null ? ec.CareAction.CareType : string.Empty,
                        Recurrence = ec.CareAction != null ? ec.CareAction.Recurrence.ToString() : string.Empty,
                        ExpectedDate = ec.ExpectedDate,
                        // Reuse the season, stage and occurrence already in this projection.
                        PendingCareTaskId = x.Status == CropSeasonStatus.Active
                            && s.Status == CropSeasonStageStatus.Active
                            && ec.EnforcementLevel == CareEnforcementLevel.Mandatory
                            && ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                            && ec.VerifiedCareTaskId == null
                            && (ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                                || reschedules.Any(a => a.SeasonalCarePlan!.CropSeasonId == x.Id
                                    && a.TargetCropSeasonStageId == ec.CropSeasonStageId
                                    && a.CareActionId == ec.CareActionId
                                    && a.AppliedExpectedDate == ec.ExpectedDate))
                                ? pendingTasks
                                    .Where(t => t.ExpectedCareId == ec.Id
                                        && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                                        && t.CropSeasonId == x.Id
                                        && t.CropSeasonStageId == s.Id
                                        && t.MemberOrchardId == x.Zone!.MemberOrchardId)
                                    .Select(t => (Guid?)t.Id)
                                    .FirstOrDefault()
                                : null,
                        EnforcementLevel = ec.EnforcementLevel,
                        AssignedOwnerUserId = ec.AssignedOwnerUserId,
                        DueWindowStart = ec.DueWindowStart,
                        DueWindowEnd = ec.DueWindowEnd,
                        ComplianceStatus = ec.ComplianceStatus
                    }).ToList()
                }).ToList(),
                RowVersion = Convert.ToBase64String(x.RowVersion)
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(
        GetCropSeasonsPagedQuery query,
        Guid ownerId,
        CancellationToken ct = default)
    {
        var baseQuery = context.CropSeasons
            .AsNoTracking()
            .Where(x => x.Zone!.MemberOrchardId == query.MemberOrchardId!.Value
                && x.Zone.MemberOrchard!.OwnerId == ownerId);

        if (query.ZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.ZoneId == query.ZoneId.Value);
        }

        if (query.VarietyId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.VarietyId == query.VarietyId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status)
            && Enum.TryParse<CropSeasonStatus>(query.Status.Trim(), ignoreCase: true, out var statusEnum))
        {
            baseQuery = baseQuery.Where(x => x.Status == statusEnum);
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var items = await baseQuery
            .OrderByDescending(x => x.StartDate)
            .ThenBy(x => x.Id)
            .Skip((query.PageNumber - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(x => new CropSeasonSummaryResponse
            {
                Id = x.Id,
                SeasonName = x.SeasonName,
                ZoneId = x.ZoneId,
                ZoneName = x.Zone != null ? x.Zone.ZoneName : string.Empty,
                VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
                Status = x.Status.ToString(),
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                HasCarePlan = x.CarePlan != null,
                ActiveStageName = x.Stages
                    .Where(s => s.Status == CropSeasonStageStatus.Active)
                    .Select(s => s.StageName)
                    .FirstOrDefault(),
                RowVersion = Convert.ToBase64String(x.RowVersion)
            })
            .ToListAsync(ct);

        return new PaginatedList<CropSeasonSummaryResponse>(items, totalCount, query.PageNumber, query.PageSize);
    }

    public async Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
    {
        return await context.Plants
            .AnyAsync(p => p.VarietyId == varietyId
                && p.LifecycleStatus == PlantLifecycleStatus.Active
                && p.PlantPosition != null
                && p.PlantPosition.PlantingRow != null
                && p.PlantPosition.PlantingRow.ZoneId == zoneId, ct);
    }

    public async Task<bool> HasUnfinishedTasksForStageAsync(Guid cropSeasonStageId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .AnyAsync(t => t.CropSeasonStageId == cropSeasonStageId
                && t.Status != CareTaskStatus.Verified
                && t.Status != CareTaskStatus.PendingScheduling
                && !(t.Status == CareTaskStatus.Cancelled
                    && t.CancellationReason != null
                    && t.CancellationReason.Trim() != string.Empty),
                ct);
    }
}
