using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class CropSeasonQueries(
    ApplicationDbContext context,
    CropSeasonFinancialCalculator financialCalculator,
    PhiAdjustmentDecisionReader phiDecisions, ICurrentUser? actor = null) : ICropSeasonQueries
{
    private bool Technical => SeasonAuthority.CanManage(actor);
    public async Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default)
    {
        var reschedules = context.CarePlanAdjustments.AsNoTracking().CurrentApprovedReschedules();
        var row = await context.CropSeasons
            .AsNoTracking()
            .AsSingleQuery()
            .Where(x => x.Id == id && (Technical ? x.Zone!.MemberOrchard!.OwnerId != null : x.Zone!.MemberOrchard!.OwnerId == ownerId))
            .Select(x => new
            {
                Active = x.Status == CropSeasonStatus.Active,
                Detail = new CropSeasonDetailResponse
                {
                    AwaitingAcknowledgment = !context.ProtocolAdoptions.Any(a => a.VarietyLifecycleId == x.BaselineLifecycleId
                        && a.MemberOrchardId == x.Zone!.MemberOrchardId && a.AdoptionStatus == ProtocolAdoptionStatus.Adopted),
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
                    RowVersion = Convert.ToBase64String(x.RowVersion)
                },
                HasOtherLinks = context.OperationalExpenses.IgnoreQueryFilters().Any(e => e.RelatedCropSeasonId == x.Id)
                    || context.HarvestRecords.Any(r => r.CropSeasonId == x.Id)
                    || context.RevenueTransactions.Any(r => r.CropSeasonId == x.Id)
                    || context.DeliveryLots.Any(l => l.CropSeasonId == x.Id)
                    || context.OrchardLayoutVersions.Any(v => v.CropSeasonId == x.Id)
                    || context.ProtocolAdoptions.Any(a => a.FirstAppliedCropSeasonId == x.Id)
                    || context.Set<SeasonProductionSummary>().Any(r => r.CropSeasonId == x.Id)
                    || context.Set<PhiEvidenceDocument>().Any(d => d.CropSeasonId == x.Id),
                Tasks = context.CareTasks.Where(t => t.CropSeasonId == x.Id)
                    .Select(t => new
                    {
                        t.Id,
                        t.CropSeasonStageId,
                        t.ExpectedCareId,
                        t.ExpectedCareOccurrenceNumber,
                        Pending = t.IsPlanGenerated && t.Status == CareTaskStatus.PendingScheduling
                            && t.MemberOrchardId == x.Zone!.MemberOrchardId,
                        BlocksClose = t.Status != CareTaskStatus.Verified && t.Status != CareTaskStatus.PendingScheduling
                            && !(t.Status == CareTaskStatus.Cancelled && t.CancellationReason != null
                                && t.CancellationReason.Trim() != string.Empty)
                    }).ToList(),
                Stages = x.Stages.OrderBy(s => s.StageOrder).Select(s => new
                {
                    Stage = new CropSeasonStageResponse
                    {
                        StageId = s.Id,
                        StageName = s.StageName,
                        StageOrder = s.StageOrder,
                        Status = s.Status.ToString(),
                        StartDate = s.StartDate,
                        ExpectedReviewDate = s.ExpectedReviewDate,
                    },
                    Cares = s.ExpectedCares.Select(ec => new
                    {
                        ec.OccurrenceNumber,
                        Eligible = x.Status == CropSeasonStatus.Active
                            && s.Status == CropSeasonStageStatus.Active
                            && ec.EnforcementLevel == CareEnforcementLevel.Mandatory
                            && ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                            && ec.VerifiedCareTaskId == null
                            && (ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                                || reschedules.Any(a => a.SeasonalCarePlan!.CropSeasonId == x.Id
                                    && a.TargetCropSeasonStageId == ec.CropSeasonStageId
                                    && a.CareActionId == ec.CareActionId
                                    && a.AppliedExpectedDate == ec.ExpectedDate)),
                        Care = new ExpectedCareResponse
                        {
                            ExpectedCareId = ec.Id,
                            CareActionId = ec.CareActionId,
                            CareType = ec.CareAction != null ? ec.CareAction.CareType : string.Empty,
                            Recurrence = ec.CareAction != null ? ec.CareAction.Recurrence.ToString() : string.Empty,
                            ExpectedDate = ec.ExpectedDate,
                            EnforcementLevel = ec.EnforcementLevel,
                            AssignedOwnerUserId = ec.AssignedOwnerUserId,
                            DueWindowStart = ec.DueWindowStart,
                            DueWindowEnd = ec.DueWindowEnd,
                            ComplianceStatus = ec.ComplianceStatus
                        }
                    }).ToList()
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        // Derive both setup permissions and the current occurrence links from the same snapshot.
        var editable = row.Active && !row.Detail.HasCarePlan && row.Stages.Count == 0
            && row.Tasks.Count == 0 && !row.HasOtherLinks;
        var pending = row.Tasks.Where(t => t.Pending)
            .ToLookup(t => (t.CropSeasonStageId, t.ExpectedCareId, t.ExpectedCareOccurrenceNumber), t => (Guid?)t.Id);
        return row.Detail with
        {
            CanEditSetup = editable,
            CanCancel = editable,
            CanClose = row.Active && !row.Tasks.Any(t => t.BlocksClose),
            Stages = row.Stages.Select(s => s.Stage with
            {
                ExpectedCares = s.Cares.Select(c => c.Care with
                {
                    PendingCareTaskId = c.Eligible
                        ? pending[(s.Stage.StageId, c.Care.ExpectedCareId, c.OccurrenceNumber)].FirstOrDefault()
                        : null
                }).ToList()
            }).ToList()
        };
    }

    public async Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(
        GetCropSeasonsPagedQuery query,
        Guid ownerId,
        CancellationToken ct = default)
    {
        var baseQuery = context.CropSeasons
            .AsNoTracking()
            .Where(x => Technical ? x.Zone!.MemberOrchard!.OwnerId != null : x.Zone!.MemberOrchard!.OwnerId == ownerId);

        if (query.MemberOrchardId.HasValue || !Technical)
        {
            baseQuery = baseQuery.Where(x => x.Zone!.MemberOrchardId == query.MemberOrchardId);
        }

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
                OrchardName = x.Zone!.MemberOrchard!.OrchardName,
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
