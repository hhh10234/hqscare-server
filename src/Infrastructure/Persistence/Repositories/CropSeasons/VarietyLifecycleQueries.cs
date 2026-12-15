using System.Data;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyLifecycleQueries(ApplicationDbContext context, PhiAdjustmentDecisionReader phiDecisions) : IVarietyLifecycleQueries
{
    public async Task<VarietyLifecycleDetailResponse?> GetDetailByIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        Guid? orchardId = null,
        CancellationToken ct = default)
    {
        var query = context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.Id == id);

        if (!isCooperativeRepresentative)
        {
            query = ApplyOwnerVisibilityFilter(query, actorUserId);
        }

        return await LoadDetailAsync(query, actorUserId, isCooperativeRepresentative, orchardId, ct);
    }

    public async Task<VarietyLifecycleDetailResponse?> GetCurrentByVarietyAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid varietyId,
        Guid? orchardId = null,
        CancellationToken ct = default)
    {
        var query = context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.VarietyId == varietyId && x.IsCurrent);

        if (!isCooperativeRepresentative)
        {
            query = ApplyOwnerVisibilityFilter(query, actorUserId);
        }

        return await LoadDetailAsync(query, actorUserId, isCooperativeRepresentative, orchardId, ct);
    }

    public async Task<PaginatedList<VarietyLifecycleSummaryResponse>> GetPagedSummaryAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? varietyId,
        ProtocolLifecycleStatus? status,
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

        var query = context.VarietyLifecycles.AsNoTracking();

        if (!isCooperativeRepresentative)
        {
            query = ApplyOwnerVisibilityFilter(query, actorUserId)
                .Where(x => x.IsCurrent);
        }
        else if (status.HasValue)
        {
            var statusValue = status.Value;
            query = query.Where(x => x.Status == statusValue);
        }
        else
        {
            query = query.Where(x => x.IsCurrent || x.Status == ProtocolLifecycleStatus.Draft);
        }

        if (varietyId.HasValue)
        {
            query = query.Where(x => x.VarietyId == varietyId.Value);
        }

        var count = await query.CountAsync(ct);

        var items = await query
            .OrderBy(x => x.Variety != null ? x.Variety.Name : string.Empty)
            .ThenByDescending(x => x.Version)
            .ThenBy(x => x.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(x => new VarietyLifecycleSummaryResponse
            {
                Id = x.Id,
                VarietyId = x.VarietyId,
                VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
                FruitTypeName = x.Variety != null && x.Variety.FruitType != null ? x.Variety.FruitType.Name : string.Empty,
                ProtocolCode = x.ProtocolCode,
                ProtocolName = x.ProtocolName,
                CurrentVersion = x.Version,
                EffectiveDate = x.EffectiveDate,
                Status = x.Status,
                StandardCode = x.StandardCode,
                ScopeType = x.ScopeType,
                AdoptedOrchardCount = isCooperativeRepresentative
                    ? x.Adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.Adopted)
                    : x.Adoptions.Count(a => a.MemberOrchard != null && a.MemberOrchard.OwnerId == actorUserId && a.AdoptionStatus == ProtocolAdoptionStatus.Adopted),
                TotalAssignedOrchardCount = isCooperativeRepresentative
                    ? x.Adoptions.Count
                    : x.Adoptions.Count(a => a.MemberOrchard != null && a.MemberOrchard.OwnerId == actorUserId),
                StageCount = x.Stages.Count,
                RowVersion = Convert.ToBase64String(x.RowVersion)
            })
            .ToListAsync(ct);

        return new PaginatedList<VarietyLifecycleSummaryResponse>(items, count, pageNumber, pageSize);
    }

    public async Task<IReadOnlyList<VarietyLifecycleVersionResponse>?> GetVersionsByLifecycleIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        CancellationToken ct = default)
    {
        var baseQuery = context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.Id == id);

        if (!isCooperativeRepresentative)
        {
            baseQuery = ApplyOwnerVisibilityFilter(baseQuery, actorUserId);
        }

        var target = await baseQuery
            .Select(x => new { x.VarietyId })
            .FirstOrDefaultAsync(ct);

        if (target is null)
        {
            return null;
        }

        var versionsQuery = context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.VarietyId == target.VarietyId);

        if (!isCooperativeRepresentative)
        {
            versionsQuery = ApplyOwnerVisibilityFilter(versionsQuery, actorUserId);
        }

        return await versionsQuery
            .OrderByDescending(x => x.Version)
            .Select(x => new VarietyLifecycleVersionResponse
            {
                Id = x.Id,
                ProtocolCode = x.ProtocolCode,
                Version = x.Version,
                EffectiveDate = x.EffectiveDate,
                IsCurrent = x.IsCurrent,
                Status = x.Status,
                ChangeSummary = x.ChangeSummary,
                ApproverFullName = x.ApproverFullName,
                ApproverTechnicalTitle = x.ApproverTechnicalTitle,
                CreatedAt = context.ChangeHistories
                    .Where(h => h.EntityType == nameof(VarietyLifecycle) && h.EntityId == x.Id)
                    .Select(h => h.ChangedAt)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
    }

    public async Task<PaginatedList<ProtocolExceptionItemResponse>> GetProtocolExceptionsPagedAsync(
        CarePlanAdjustmentApprovalStatus? approvalStatus,
        Guid? varietyId,
        Guid? memberOrchardId,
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

        var query = context.CarePlanAdjustments
            .AsNoTracking()
            .Where(a => a.DeviationClassification == CarePlanDeviationClassification.MajorExceptionRequired
                     && a.SeasonalCarePlan != null
                     && a.SeasonalCarePlan.CropSeason != null
                     && a.SeasonalCarePlan.CropSeason.Zone != null
                     && a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard != null);

        if (approvalStatus.HasValue)
        {
            var statusFilter = approvalStatus.Value;
            query = query.Where(a => a.ApprovalStatus == statusFilter);
        }

        if (varietyId.HasValue)
        {
            var vid = varietyId.Value;
            query = query.Where(a => a.SeasonalCarePlan!.CropSeason!.VarietyId == vid);
        }

        if (memberOrchardId.HasValue)
        {
            var oid = memberOrchardId.Value;
            query = query.Where(a => a.SeasonalCarePlan!.CropSeason!.Zone!.MemberOrchardId == oid);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(a => a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview)
            .ThenBy(a => a.EffectiveDate)
            .ThenBy(a => a.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(a => new ProtocolExceptionItemResponse
            {
                AdjustmentId = a.Id,
                CropSeasonId = a.SeasonalCarePlan!.CropSeasonId,
                SeasonRowVersion = Convert.ToBase64String(a.SeasonalCarePlan.CropSeason!.RowVersion),
                SeasonName = a.SeasonalCarePlan.CropSeason!.SeasonName,
                MemberOrchardId = a.SeasonalCarePlan.CropSeason.Zone!.MemberOrchardId,
                OrchardName = a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard!.OrchardName,
                OwnerFullName = a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard.Owner != null
                    ? a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard.Owner!.FullName
                    : string.Empty,
                VarietyId = a.SeasonalCarePlan.CropSeason.VarietyId,
                VarietyName = a.SeasonalCarePlan.CropSeason.Variety != null
                    ? a.SeasonalCarePlan.CropSeason.Variety.Name
                    : string.Empty,
                CareActionId = a.CareActionId,
                CareType = a.CareAction != null ? a.CareAction.CareType : string.Empty,
                EnforcementLevel = a.CareAction != null ? a.CareAction.EnforcementLevel : CareEnforcementLevel.Mandatory,
                BaselineRuleSnapshot = a.BaselineRuleSnapshot,
                OriginalRule = a.OriginalRule,
                AdjustedRule = a.AdjustedRule,
                Reason = a.Reason,
                EffectiveDate = a.EffectiveDate,
                NewCycleIntervalDays = a.NewCycleIntervalDays,
                NewOneTimeDate = a.NewOneTimeDate,
                DeviationClassification = a.DeviationClassification,
                ApprovalStatus = a.ApprovalStatus,
                ReviewedAt = a.ReviewedAt,
                ReviewerCredentialRef = a.ReviewerCredentialRef,
                ReviewDecisionNote = a.ReviewDecisionNote,
                CreatedAt = EF.Property<DateTimeOffset>(a, "CreatedAt")
            })
            .ToListAsync(ct);

        var decisions = await phiDecisions.ReadAsync(items.Select(item => item.AdjustmentId).ToArray(), ct);
        var assessed = items.Select(item => decisions.TryGetValue(item.AdjustmentId, out var decision)
            ? item with { PhiDecision = decision } : item).ToList();
        return new PaginatedList<ProtocolExceptionItemResponse>(assessed, totalCount, pageNumber, pageSize);
    }

    private static IQueryable<VarietyLifecycle> ApplyOwnerVisibilityFilter(
        IQueryable<VarietyLifecycle> query,
        Guid actorUserId)
    {
        return query.Where(x =>
            (x.Status == ProtocolLifecycleStatus.Published || x.Status == ProtocolLifecycleStatus.Superseded)
            && (x.ScopeType == ProtocolScopeType.AllVarietyOrchards
                || x.Adoptions.Any(a => a.MemberOrchard != null && a.MemberOrchard.OwnerId == actorUserId)));
    }

    private async Task<VarietyLifecycleDetailResponse?> LoadDetailAsync(
        IQueryable<VarietyLifecycle> query,
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? orchardId,
        CancellationToken ct)
    {
        var detail = ProjectDetail(query, actorUserId, isCooperativeRepresentative, orchardId);
        var snapshotState = await context.Database
            .SqlQueryRaw<int>(
                "SELECT CAST([snapshot_isolation_state] AS int) AS [Value] FROM [sys].[databases] WHERE [database_id] = DB_ID()")
            .FirstOrDefaultAsync(ct);

        if (snapshotState == 1)
        {
            try
            {
                // A split projection avoids multiplying each adoption by every stage/action row.
                // All statements must still see the same version, visibility and child rows.
                await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Snapshot, ct);
                var result = await detail.AsSplitQuery().FirstOrDefaultAsync(ct);
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (SqlException ex) when (ex.Number is 3951 or 3952)
            {
                // The database can disable snapshot isolation between the check and the first read.
            }
        }

        return await detail.AsSingleQuery().FirstOrDefaultAsync(ct);
    }

    private static IQueryable<VarietyLifecycleDetailResponse> ProjectDetail(
        IQueryable<VarietyLifecycle> query,
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? orchardId)
    {
        return query.Select(x => new VarietyLifecycleDetailResponse
        {
            Id = x.Id,
            VarietyId = x.VarietyId,
            VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
            FruitTypeName = x.Variety != null && x.Variety.FruitType != null ? x.Variety.FruitType.Name : string.Empty,
            ProtocolCode = x.ProtocolCode,
            ProtocolName = x.ProtocolName,
            Version = x.Version,
            EffectiveDate = x.EffectiveDate,
            IsCurrent = x.IsCurrent,
            Status = x.Status,
            StandardCode = x.StandardCode,
            StandardVersion = x.StandardVersion,
            TechnicalReference = x.TechnicalReference,
            ScopeType = x.ScopeType,
            ApproverFullName = x.ApproverFullName,
            ApproverTechnicalTitle = x.ApproverTechnicalTitle,
            ApproverCredentialRef = x.ApproverCredentialRef,
            ApprovedAt = x.ApprovedAt,
            ChangeSummary = x.ChangeSummary,
            CurrentOrchardAdoptionId = x.Adoptions
                .Where(a => a.MemberOrchard != null
                         && a.MemberOrchard.OwnerId == actorUserId
                         && (!orchardId.HasValue || a.MemberOrchardId == orchardId.Value))
                .Select(a => (Guid?)a.Id)
                .FirstOrDefault(),
            CurrentOrchardAdoptionStatus = x.Adoptions
                .Where(a => a.MemberOrchard != null
                         && a.MemberOrchard.OwnerId == actorUserId
                         && (!orchardId.HasValue || a.MemberOrchardId == orchardId.Value))
                .Select(a => (ProtocolAdoptionStatus?)a.AdoptionStatus)
                .FirstOrDefault(),
            Adoptions = isCooperativeRepresentative
                ? x.Adoptions.Select(a => new ProtocolAdoptionSummaryResponse
                {
                    Id = a.Id,
                    MemberOrchardId = a.MemberOrchardId,
                    OrchardName = a.MemberOrchard != null ? a.MemberOrchard.OrchardName : string.Empty,
                    AdoptionStatus = a.AdoptionStatus,
                    AssignedAt = a.AssignedAt,
                    AcknowledgedAt = a.AcknowledgedAt,
                    FirstAppliedCropSeasonId = a.FirstAppliedCropSeasonId
                }).ToList()
                : new List<ProtocolAdoptionSummaryResponse>(),
            RowVersion = Convert.ToBase64String(x.RowVersion),
            Stages = x.Stages.OrderBy(s => s.StageOrder).Select(s => new LifecycleStageResponse
            {
                Id = s.Id,
                StageOrder = s.StageOrder,
                StageName = s.StageName,
                TechnicalGuidance = s.TechnicalGuidance,
                Description = s.Description,
                VietGapClauseRef = s.VietGapClauseRef,
                SeasonalStages = s.SeasonalStages.OrderBy(ss => ss.StageOrder).Select(ss => new SeasonalStageResponse
                {
                    Id = ss.Id,
                    StageOrder = ss.StageOrder,
                    StageName = ss.StageName,
                    ExpectedDurationDays = ss.ExpectedDurationDays,
                    Description = ss.Description,
                    TransitionCriteria = ss.TransitionCriteria,
                    VietGapClauseRef = ss.VietGapClauseRef,
                    CareActions = ss.CareActions.Select(ca => new CareActionResponse
                    {
                        Id = ca.Id,
                        CareType = ca.CareType,
                        Recurrence = ca.Recurrence,
                        CycleIntervalDays = ca.CycleIntervalDays,
                        Milestone = ca.Milestone,
                        Instructions = ca.Instructions,
                        DefaultInputProductId = ca.DefaultInputProductId,
                        DefaultInputProductName = ca.DefaultInputProduct != null ? ca.DefaultInputProduct.ProductName : null,
                        DefaultInputProductRegistrationCode = ca.ProtocolProductBasis != null
                            ? ca.ProtocolProductRegistrationCode
                            : ca.DefaultInputProduct != null ? ca.DefaultInputProduct.RegistrationCode : null,
                        DefaultInputProductVietGapStatus = ca.DefaultInputProduct != null ? ca.DefaultInputProduct.VietGapPermittedStatus : null,
                        PreHarvestIntervalDays = ca.ProtocolProductPhiDays ?? (ca.DefaultInputProduct != null ? ca.DefaultInputProduct.PreHarvestIntervalDays : null),
                        DefaultQuantity = ca.DefaultQuantity,
                        EnforcementLevel = ca.EnforcementLevel,
                        VietGapCriterionCode = ca.VietGapCriterionCode,
                        AllowedToleranceDays = ca.AllowedToleranceDays,
                        RecommendedDosage = ca.RecommendedDosage,
                        PreHarvestCutoffDays = ca.PreHarvestCutoffDays,
                        ProtocolProductBasis = ca.ProtocolProductBasis
                    }).ToList()
                }).ToList()
            }).ToList()
        });
    }
}
