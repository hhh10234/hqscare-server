using System.Data;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyLifecycleQueries(
    ApplicationDbContext context, PhiAdjustmentDecisionReader phiDecisions, TimeProvider clock, OrchardProtocolRollout? rollout = null)
    : IVarietyLifecycleQueries
{
    private bool UseOrchardScopes => rollout?.Enabled == true;

    public async Task<VarietyLifecycleDetailResponse?> GetDetailByIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        Guid? orchardId = null,
        CancellationToken ct = default)
    {
        var orchard = await ResolveOrchardAsync(actorUserId, isCooperativeRepresentative, orchardId, ct);
        if (orchard is null && (!isCooperativeRepresentative || orchardId.HasValue))
        {
            return null;
        }

        var query = context.VarietyLifecycles.AsNoTracking().Where(x => x.Id == id);
        if (!isCooperativeRepresentative)
        {
            query = OwnerVisible(query, orchard!.Id);
        }

        var today = clock.GetVietnamToday();
        var current = Current(today, orchard?.Id);
        if (orchard?.IsActive == false)
        {
            current = current.Where(_ => false);
        }

        return await LoadDetailAsync(query, current, today, actorUserId, isCooperativeRepresentative, orchard?.Id, orchard?.IsActive == true, ct);
    }

    public async Task<Result<VarietyLifecycleDetailResponse>> GetCurrentByVarietyAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid varietyId,
        Guid? orchardId = null,
        CancellationToken ct = default)
    {
        var orchard = await ResolveOrchardAsync(actorUserId, isCooperativeRepresentative, orchardId, ct);
        if ((orchard is null && (!isCooperativeRepresentative || orchardId.HasValue)) || orchard?.IsActive == false)
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(varietyId));
        }

        var today = clock.GetVietnamToday();
        if (await Conflicts(today, orchard?.Id).AnyAsync(x => x.VarietyId == varietyId, ct))
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
        }

        var current = Current(today, orchard?.Id);
        if (orchard is null
            && await current.Where(protocol => protocol.VarietyId == varietyId).OrderBy(protocol => protocol.Id).Skip(1).AnyAsync(ct))
        {
            return Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.ScopeConflict);
        }

        var detail = await LoadDetailAsync(current.Where(x => x.VarietyId == varietyId), current, today,
            actorUserId, isCooperativeRepresentative, orchard?.Id, orchard?.IsActive == true, ct);
        return detail is null
            ? Result.Failure<VarietyLifecycleDetailResponse>(VarietyLifecycleErrors.NotFound(varietyId))
            : Result.Success(detail);
    }

    public async Task<Result<PaginatedList<VarietyLifecycleSummaryResponse>>> GetPagedSummaryAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? varietyId,
        ProtocolLifecycleStatus? status,
        int pageNumber,
        int pageSize,
        Guid? orchardId = null,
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

        var orchard = await ResolveOrchardAsync(actorUserId, isCooperativeRepresentative, orchardId, ct);
        if (orchard is null && orchardId.HasValue)
        {
            return Result.Failure<PaginatedList<VarietyLifecycleSummaryResponse>>(VarietyLifecycleErrors.NotFound(orchardId.Value));
        }

        if (!isCooperativeRepresentative && orchard is null)
        {
            return Result.Success(new PaginatedList<VarietyLifecycleSummaryResponse>([], 0, pageNumber, pageSize));
        }

        var today = clock.GetVietnamToday();
        var current = Current(today, orchard?.Id);
        if ((!isCooperativeRepresentative || !status.HasValue && (!UseOrchardScopes || orchard is not null))
            && await Conflicts(today, orchard?.Id).AnyAsync(x => !varietyId.HasValue || x.VarietyId == varietyId.Value, ct))
        {
            return Result.Failure<PaginatedList<VarietyLifecycleSummaryResponse>>(VarietyLifecycleErrors.ScopeConflict);
        }

        var query = context.VarietyLifecycles.AsNoTracking();
        if (!isCooperativeRepresentative)
        {
            var visible = EffectiveProtocolQuery.VisibleByGrant(context, query, orchard!.Id);
            if (status.HasValue)
            {
                visible = visible.Where(protocol => protocol.Status == status.Value);
            }
            query = EffectiveProtocolQuery.ReadByVariety(context, UseOrchardScopes, visible,
                orchard.IsActive ? current : current.Where(_ => false));
        }
        else if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }
        else
        {
            var final = EffectiveProtocolQuery.FinalVarieties(context);
            query = query.Where(x => x.Status == ProtocolLifecycleStatus.Draft ||
                (UseOrchardScopes || final.Contains(x.VarietyId)
                    ? x.Status == ProtocolLifecycleStatus.Published
                    : current.Any(c => c.Id == x.Id)));
        }

        if (varietyId.HasValue)
        {
            query = query.Where(x => x.VarietyId == varietyId.Value);
        }

        var count = await query.CountAsync(ct);
        var resolvedOrchardId = orchard?.Id;
        var scoped = UseOrchardScopes;
        var transitioned = EffectiveProtocolQuery.FinalVarieties(context);
        var canSelect = orchard?.IsActive == true;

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
                EffectiveTo = x.EffectiveTo,
                ReviewOn = x.ReviewOn,
                Availability = !scoped && !transitioned.Contains(x.VarietyId) ? null
                    : x.Status == ProtocolLifecycleStatus.Draft ? "Draft"
                    : current.Any(c => c.Id == x.Id) ? "Current version"
                    : x.Status == ProtocolLifecycleStatus.Published && x.EffectiveDate > today ? "Scheduled version"
                    : x.EffectiveTo < today ? "Expired version" : "Historical version",
                Status = x.Status,
                StandardCode = x.StandardCode,
                ScopeType = x.ScopeType,
                CanSelectForNewSeason = canSelect && current.Any(c => c.Id == x.Id),
                AdoptedOrchardCount = isCooperativeRepresentative
                    ? x.Adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.Adopted)
                    : x.Adoptions.Count(a => a.MemberOrchardId == resolvedOrchardId && a.AdoptionStatus == ProtocolAdoptionStatus.Adopted),
                TotalAssignedOrchardCount = isCooperativeRepresentative
                    ? x.Adoptions.Count
                    : x.Adoptions.Count(a => a.MemberOrchardId == resolvedOrchardId),
                StageCount = x.Stages.Count,
                RowVersion = Convert.ToBase64String(x.RowVersion)
            })
            .ToListAsync(ct);

        return Result.Success(new PaginatedList<VarietyLifecycleSummaryResponse>(items, count, pageNumber, pageSize));
    }

    public async Task<IReadOnlyList<VarietyLifecycleVersionResponse>?> GetVersionsByLifecycleIdAsync(
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid id,
        Guid? orchardId = null,
        CancellationToken ct = default)
    {
        var orchard = await ResolveOrchardAsync(actorUserId, isCooperativeRepresentative, orchardId, ct);
        if (orchard is null && (!isCooperativeRepresentative || orchardId.HasValue))
        {
            return null;
        }

        var visible = context.VarietyLifecycles.AsNoTracking();
        if (!isCooperativeRepresentative)
        {
            visible = OwnerVisible(visible, orchard!.Id);
        }

        var varietyId = await visible.Where(x => x.Id == id).Select(x => (Guid?)x.VarietyId).FirstOrDefaultAsync(ct);
        if (varietyId is null)
        {
            return null;
        }

        var today = clock.GetVietnamToday();
        var current = Current(today, orchard?.Id);
        if (orchard?.IsActive == false)
        {
            current = current.Where(_ => false);
        }

        var scoped = UseOrchardScopes;
        var transitioned = EffectiveProtocolQuery.FinalVarieties(context);
        return await visible.Where(x => x.VarietyId == varietyId)
            .OrderByDescending(x => x.Version)
            .Select(x => new VarietyLifecycleVersionResponse
            {
                Id = x.Id,
                ProtocolCode = x.ProtocolCode,
                Version = x.Version,
                EffectiveDate = x.EffectiveDate,
                EffectiveTo = x.EffectiveTo,
                BaseLifecycleId = x.BaseLifecycleId,
                Availability = !scoped && !transitioned.Contains(x.VarietyId) ? null
                    : x.Status == ProtocolLifecycleStatus.Draft ? "Draft"
                    : current.Any(c => c.Id == x.Id) ? "Current version"
                    : x.Status == ProtocolLifecycleStatus.Published && x.EffectiveDate > today ? "Scheduled version"
                    : x.EffectiveTo < today ? "Expired version" : "Historical version",
                IsCurrent = current.Any(c => c.Id == x.Id),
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

    private Task<OrchardContext?> ResolveOrchardAsync(Guid actorUserId, bool isCooperativeRepresentative, Guid? orchardId, CancellationToken ct)
    {
        if (isCooperativeRepresentative && orchardId is null)
        {
            return Task.FromResult<OrchardContext?>(null);
        }

        return context.MemberOrchards.AsNoTracking()
            .Where(orchard => (isCooperativeRepresentative || orchard.OwnerId == actorUserId)
                && (!orchardId.HasValue || orchard.Id == orchardId.Value))
            .Select(orchard => new OrchardContext(orchard.Id, orchard.Status == OrchardStatus.Active))
            .SingleOrDefaultAsync(ct);
    }

    private IQueryable<VarietyLifecycle> OwnerVisible(IQueryable<VarietyLifecycle> query, Guid orchardId)
    {
        var visible = EffectiveProtocolQuery.Visible(context, UseOrchardScopes, orchardId);
        return query.Where(x => visible.Any(p => p.Id == x.Id));
    }

    private IQueryable<VarietyLifecycle> Current(DateOnly today, Guid? orchardId)
    {
        if (UseOrchardScopes)
        {
            return EffectiveProtocolQuery.ScopedCurrent(context, today, orchardId);
        }

        var protocols = context.VarietyLifecycles.AsNoTracking();
        var conflicts = EffectiveProtocolQuery.Conflicts(protocols, today);
        var current = EffectiveProtocolQuery.Current(protocols, today)
            .Where(protocol => !conflicts.Any(conflict => conflict.VarietyId == protocol.VarietyId));
        var legacy = orchardId.HasValue ? EffectiveProtocolQuery.DeliveredTo(current, orchardId.Value) : current;
        return EffectiveProtocolQuery.ReadByVariety(context, false,
            EffectiveProtocolQuery.ScopedCurrent(context, today, orchardId), legacy);
    }

    private IQueryable<VarietyLifecycle> Conflicts(DateOnly today, Guid? orchardId)
    {
        if (UseOrchardScopes)
        {
            return EffectiveProtocolQuery.ScopedConflicts(context, today, orchardId);
        }

        var conflicts = EffectiveProtocolQuery.Conflicts(context.VarietyLifecycles.AsNoTracking(), today);
        var legacy = orchardId.HasValue ? EffectiveProtocolQuery.DeliveredTo(conflicts, orchardId.Value) : conflicts;
        return EffectiveProtocolQuery.ReadByVariety(context, false,
            EffectiveProtocolQuery.ScopedConflicts(context, today, orchardId), legacy);
    }

    private sealed record OrchardContext(Guid Id, bool IsActive);

    private async Task<VarietyLifecycleDetailResponse?> LoadDetailAsync(
        IQueryable<VarietyLifecycle> query,
        IQueryable<VarietyLifecycle> current,
        DateOnly today,
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? orchardId,
        bool canSelect,
        CancellationToken ct)
    {
        var detail = ProjectDetail(query, current, today, actorUserId, isCooperativeRepresentative, orchardId, canSelect);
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

    private IQueryable<VarietyLifecycleDetailResponse> ProjectDetail(
        IQueryable<VarietyLifecycle> query,
        IQueryable<VarietyLifecycle> current,
        DateOnly today,
        Guid actorUserId,
        bool isCooperativeRepresentative,
        Guid? orchardId,
        bool canSelect)
    {
        var scoped = UseOrchardScopes;
        var transitioned = EffectiveProtocolQuery.FinalVarieties(context);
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
            EffectiveTo = x.EffectiveTo,
            ReviewOn = x.ReviewOn,
            BaseLifecycleId = x.BaseLifecycleId,
            OrchardScopesEnabled = scoped,
            CanRevise = isCooperativeRepresentative && (x.Status == ProtocolLifecycleStatus.Draft
                || x.Status == ProtocolLifecycleStatus.Published && (scoped || !transitioned.Contains(x.VarietyId) && current.Any(c => c.Id == x.Id))),
            Availability = !scoped && !transitioned.Contains(x.VarietyId) ? null
                : x.Status == ProtocolLifecycleStatus.Draft ? "Draft"
                : current.Any(c => c.Id == x.Id) ? "Current version"
                : x.Status == ProtocolLifecycleStatus.Published && x.EffectiveDate > today ? "Scheduled version"
                : x.EffectiveTo < today ? "Expired version" : "Historical version",
            IsCurrent = current.Any(c => c.Id == x.Id),
            CanSelectForNewSeason = canSelect && current.Any(c => c.Id == x.Id),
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
            CurrentOrchardAssignedAt = x.Adoptions.Where(a => a.MemberOrchard != null && a.MemberOrchard.OwnerId == actorUserId
                    && (!orchardId.HasValue || a.MemberOrchardId == orchardId.Value))
                .Select(a => (DateTimeOffset?)a.AssignedAt).FirstOrDefault(),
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
            CurrentOrchardAcknowledgmentSource = x.Adoptions
                .Where(a => a.MemberOrchard != null && a.MemberOrchard.OwnerId == actorUserId
                    && (!orchardId.HasValue || a.MemberOrchardId == orchardId.Value))
                .Select(a => a.AcknowledgmentSource ?? (a.AdoptionStatus == ProtocolAdoptionStatus.Adopted
                    ? ProtocolAcknowledgmentSource.UnknownLegacy : (ProtocolAcknowledgmentSource?)null))
                .FirstOrDefault(),
            Adoptions = isCooperativeRepresentative
                ? x.Adoptions.Select(a => new ProtocolAdoptionSummaryResponse
                {
                    Id = a.Id,
                    MemberOrchardId = a.MemberOrchardId,
                    OrchardName = a.MemberOrchard != null ? a.MemberOrchard.OrchardName : string.Empty,
                    AdoptionStatus = a.AdoptionStatus,
                    AcknowledgmentSource = a.AcknowledgmentSource ?? (a.AdoptionStatus == ProtocolAdoptionStatus.Adopted
                        ? ProtocolAcknowledgmentSource.UnknownLegacy : (ProtocolAcknowledgmentSource?)null),
                    AssignedAt = a.AssignedAt,
                    AcknowledgedAt = a.AcknowledgedAt,
                    ActiveSeasons = (from plan in context.SeasonalCarePlans
                                     join season in context.CropSeasons on plan.CropSeasonId equals season.Id
                                     where season.Zone!.MemberOrchardId == a.MemberOrchardId
                                         && season.VarietyId == x.VarietyId && season.Status == CropSeasonStatus.Active
                                     orderby season.StartDate descending, season.Id
                                     select new ActiveProtocolSeason(season.Id, season.SeasonName, plan.AppliedLifecycleVersion)).ToList(),
                    FirstAppliedCropSeasonId = (!scoped && !transitioned.Contains(x.VarietyId)) || context.SeasonalCarePlans.Any(plan =>
                        plan.CropSeasonId == a.FirstAppliedCropSeasonId && plan.ProtocolAdoptionId == a.Id)
                        ? a.FirstAppliedCropSeasonId : null
                }).ToList()
                : new List<ProtocolAdoptionSummaryResponse>(),
            ScopeRows = (scoped || transitioned.Contains(x.VarietyId)) && isCooperativeRepresentative
                ? (from scope in context.ProtocolOrchardScopes
                   join orchard in context.MemberOrchards on scope.MemberOrchardId equals orchard.Id
                   where scope.VarietyLifecycleId == x.Id
                   orderby orchard.OrchardName, scope.ValidFrom
                   select new ProtocolOrchardScopeResponse(orchard.Id, orchard.OrchardName, scope.ValidFrom,
                       scope.ValidTo, scope.State, scope.Reason)).ToList()
                : new List<ProtocolOrchardScopeResponse>(),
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
