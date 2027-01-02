using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Common;
using HQSCare.Application.Features.ProtocolCompliance;
using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class ProtocolComplianceQueries(ApplicationDbContext dbContext, IPhiComplianceQueries phiComplianceQueries, OrchardProtocolRollout? protocolRollout = null)
    : IProtocolComplianceQueries
{
    private readonly ApplicationDbContext _dbContext = dbContext;

    public async Task<ProtocolComplianceReportResponse> GetComplianceReportAsync(
        DateOnly asOfDate,
        DateOnly periodStart,
        DateOnly periodEnd,
        int lookaheadDays,
        Guid? varietyId,
        Guid? memberOrchardId,
        CropSeasonStatus? seasonStatus,
        Guid? varietyLifecycleId = null,
        CancellationToken cancellationToken = default)
    {
        var (report, _) = await BuildReportAsync(
            asOfDate, periodStart, periodEnd, lookaheadDays, varietyId, memberOrchardId, seasonStatus, varietyLifecycleId, cancellationToken);
        return report;
    }

    private async Task<(ProtocolComplianceReportResponse Report, MandatoryOccurrenceSnapshot Occurrences)> BuildReportAsync(
        DateOnly asOfDate,
        DateOnly periodStart,
        DateOnly periodEnd,
        int lookaheadDays,
        Guid? varietyId,
        Guid? memberOrchardId,
        CropSeasonStatus? seasonStatus,
        Guid? varietyLifecycleId,
        CancellationToken cancellationToken)
    {
        var lookaheadEndDate = asOfDate.AddDays(lookaheadDays);

        var scoped = protocolRollout?.Enabled == true;
        var transitioned = EffectiveProtocolQuery.FinalVarieties(_dbContext);
        var published = EffectiveProtocolQuery.Published(_dbContext, scoped, asOfDate, memberOrchardId);
        var publishedProtocolsCount = await published.AsNoTracking()
            .Where(v => (!varietyId.HasValue || v.VarietyId == varietyId.Value)
                     && (!varietyLifecycleId.HasValue || v.Id == varietyLifecycleId.Value))
            .CountAsync(cancellationToken);

        var adoptions = await _dbContext.ProtocolAdoptions
            .AsNoTracking()
            .Where(a => a.VarietyLifecycle != null
                     && a.MemberOrchard != null
                     && (!varietyId.HasValue || a.VarietyLifecycle.VarietyId == varietyId.Value)
                     && (!varietyLifecycleId.HasValue || a.VarietyLifecycleId == varietyLifecycleId.Value)
                     && (!memberOrchardId.HasValue || a.MemberOrchardId == memberOrchardId.Value))
            .OrderByDescending(a => a.AssignedAt)
            .ThenBy(a => a.MemberOrchard!.OrchardName)
            .Select(a => new ProtocolAdoptionReportItemResponse(
                a.Id,
                a.VarietyLifecycleId,
                a.VarietyLifecycle!.ProtocolCode,
                a.VarietyLifecycle.ProtocolName,
                a.VarietyLifecycle.Version,
                a.VarietyLifecycle.VarietyId,
                a.VarietyLifecycle.Variety != null ? a.VarietyLifecycle.Variety.Name : string.Empty,
                a.MemberOrchardId,
                a.MemberOrchard!.OrchardName,
                a.MemberOrchard.OwnerId ?? Guid.Empty,
                a.MemberOrchard.Owner != null ? a.MemberOrchard.Owner.FullName : string.Empty,
                a.AdoptionStatus,
                a.AssignedAt,
                a.AcknowledgedAt,
                (!scoped && !transitioned.Contains(a.VarietyLifecycle.VarietyId)) || _dbContext.SeasonalCarePlans.Any(plan =>
                    plan.CropSeasonId == a.FirstAppliedCropSeasonId && plan.ProtocolAdoptionId == a.Id)
                    ? a.FirstAppliedCropSeasonId : null))
            .ToListAsync(cancellationToken);

        var filteredSeasons = await _dbContext.CropSeasons
            .AsNoTracking()
            .Where(s => s.Zone != null
                     && s.Zone.MemberOrchard != null
                     && (!varietyId.HasValue || s.VarietyId == varietyId.Value)
                     && (!varietyLifecycleId.HasValue || s.BaselineLifecycleId == varietyLifecycleId.Value)
                     && (!memberOrchardId.HasValue || s.Zone.MemberOrchardId == memberOrchardId.Value)
                     && (!seasonStatus.HasValue || s.Status == seasonStatus.Value))
            .Select(s => new SeasonHeaderProjection(
                s.Id,
                s.Status,
                s.Zone!.MemberOrchardId,
                s.Zone.MemberOrchard!.OrchardName,
                s.Zone.MemberOrchard.OwnerId ?? Guid.Empty,
                s.Zone.MemberOrchard.Owner != null ? s.Zone.MemberOrchard.Owner.FullName : string.Empty))
            .ToListAsync(cancellationToken);

        var seasonIds = filteredSeasons.Select(s => s.CropSeasonId).ToList();

        var mandatoryItems = seasonIds.Count == 0
            ? []
            : await _dbContext.ExpectedCares
                .AsNoTracking()
                .Where(e => e.EnforcementLevel == CareEnforcementLevel.Mandatory
                         && e.CropSeasonStage != null
                         && seasonIds.Contains(e.CropSeasonStage.CropSeasonId))
                .OrderBy(e => e.ExpectedDate)
                .ThenBy(e => e.Id)
                .Select(e => new UpcomingMandatoryCareItemResponse(
                    e.Id,
                    e.CropSeasonStage!.CropSeasonId,
                    e.CropSeasonStage.CropSeason!.SeasonName,
                    e.CropSeasonStageId,
                    e.CropSeasonStage.StageName,
                    e.CropSeasonStage.CropSeason.Zone!.MemberOrchardId,
                    e.CropSeasonStage.CropSeason.Zone.MemberOrchard!.OrchardName,
                    e.AssignedOwnerUserId ?? (e.CropSeasonStage.CropSeason.Zone.MemberOrchard.OwnerId ?? Guid.Empty),
                    e.AssignedOwnerUser != null
                        ? e.AssignedOwnerUser.FullName
                        : (e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner != null
                            ? e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner!.FullName
                            : string.Empty),
                    e.CareActionId,
                    e.CareAction != null ? e.CareAction.CareType : string.Empty,
                    e.CareAction != null ? e.CareAction.VietGapCriterionCode : null,
                    e.EnforcementLevel,
                    e.ExpectedDate,
                    e.DueWindowStart,
                    e.DueWindowEnd,
                    e.ComplianceStatus,
                    e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                        && e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                        && e.DueWindowEnd < asOfDate))
                .ToListAsync(cancellationToken);

        var activeSeasonIds = filteredSeasons
            .Where(s => s.Status == CropSeasonStatus.Active)
            .Select(s => s.CropSeasonId)
            .ToHashSet();

        var upcomingMandatoryCareItems = mandatoryItems
            .Where(e => activeSeasonIds.Contains(e.CropSeasonId)
                     && e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                     && e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                     && (e.IsOverdue || (e.DueWindowStart <= lookaheadEndDate && e.DueWindowEnd >= asOfDate)))
            .ToList();

        var deviations = seasonIds.Count == 0
            ? []
            : await _dbContext.CarePlanAdjustments
                .AsNoTracking()
                .Where(a => a.SeasonalCarePlan != null
                         && seasonIds.Contains(a.SeasonalCarePlan.CropSeasonId)
                         && a.DeviationClassification != CarePlanDeviationClassification.WithinTolerance)
                .OrderByDescending(a => a.EffectiveDate)
                .ThenBy(a => a.Id)
                .Select(a => new ProtocolDeviationSummaryItemResponse(
                    a.Id,
                    a.SeasonalCarePlan!.CropSeasonId,
                    a.SeasonalCarePlan.CropSeason!.SeasonName,
                    a.SeasonalCarePlan.CropSeason.Zone!.MemberOrchardId,
                    a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard!.OrchardName,
                    a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard.Owner != null
                        ? a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard.Owner!.FullName
                        : string.Empty,
                    a.CareActionId,
                    a.CareAction != null ? a.CareAction.CareType : string.Empty,
                    a.CareAction != null ? a.CareAction.EnforcementLevel : CareEnforcementLevel.Mandatory,
                    a.BaselineRuleSnapshot,
                    a.OriginalRule,
                    a.AdjustedRule,
                    a.Reason,
                    a.EffectiveDate,
                    a.DeviationClassification,
                    a.ApprovalStatus,
                    a.Status,
                    a.ReviewedAt,
                    a.ReviewerCredentialRef,
                    a.AppliedAt))
                .ToListAsync(cancellationToken);

        var harvestCandidates = await _dbContext.HarvestRecords.AsNoTracking()
            .Where(h => seasonIds.Contains(h.CropSeasonId)
                     && h.HarvestDate >= periodStart && h.HarvestDate <= periodEnd)
            .OrderByDescending(h => h.HarvestDate).ThenBy(h => h.Id)
            .Select(h => new
            {
                h.Id,
                h.CropSeasonId,
                h.ZoneId,
                h.HarvestDate,
                SeasonName = h.CropSeason!.SeasonName,
                OrchardId = h.CropSeason.Zone!.MemberOrchardId,
                OrchardName = h.CropSeason.Zone.MemberOrchard!.OrchardName,
                ZoneName = h.Zone != null ? h.Zone.ZoneName : string.Empty
            }).ToListAsync(cancellationToken);
        var assessments = await phiComplianceQueries.AssessBatchAsync(harvestCandidates
            .Select(h => new PhiAssessmentTarget(h.CropSeasonId, h.ZoneId, h.Id, null, h.HarvestDate))
            .ToArray(), cancellationToken);
        var phiWarnings = harvestCandidates.Select(h =>
        {
            var assessment = assessments[new PhiAssessmentTarget(h.CropSeasonId, h.ZoneId, h.Id, null, h.HarvestDate)];
            return new PhiWarningReportItemResponse(h.Id, h.CropSeasonId, h.SeasonName, h.OrchardId,
                h.OrchardName, h.ZoneId, h.ZoneName, h.HarvestDate, PhiAssessmentPresentation.WarningDetails(assessment) ?? string.Empty,
                assessment.Status, assessment.ReasonCodes, assessment.EarliestSafeHarvestDate);
        }).Where(h => h.PhiStatus != PhiAssessmentStatus.Compliant).ToList();

        var orchardMeta = new Dictionary<Guid, (string OrchardName, Guid OwnerId, string OwnerName)>();
        foreach (var a in adoptions)
        {
            orchardMeta.TryAdd(a.MemberOrchardId, (a.OrchardName, a.OwnerUserId, a.OwnerFullName));
        }
        foreach (var s in filteredSeasons)
        {
            orchardMeta.TryAdd(s.MemberOrchardId, (s.OrchardName, s.OwnerUserId, s.OwnerFullName));
        }

        var occurrenceSnapshot = await ReadMandatoryOccurrencesAsync(
            seasonIds, asOfDate, periodStart, periodEnd, cancellationToken);

        var orchardSummaries = orchardMeta
            .OrderBy(kvp => kvp.Value.OrchardName, StringComparer.OrdinalIgnoreCase)
            .Select(kvp => BuildOrchardSummary(
                kvp.Key,
                kvp.Value.OrchardName,
                kvp.Value.OwnerId,
                kvp.Value.OwnerName,
                adoptions.Where(a => a.MemberOrchardId == kvp.Key).ToList(),
                filteredSeasons.Count(s => s.MemberOrchardId == kvp.Key),
                occurrenceSnapshot.ForOrchard(kvp.Key),
                deviations.Where(d => d.MemberOrchardId == kvp.Key).ToList(),
                phiWarnings.Where(p => p.MemberOrchardId == kvp.Key).ToList()))
            .ToList();

        var totals = occurrenceSnapshot.CalculateTotals();

        var overview = new ProtocolComplianceOverviewResponse(
            PublishedProtocolsCount: publishedProtocolsCount,
            TotalAdoptionsCount: adoptions.Count,
            PendingAcknowledgmentCount: adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment),
            AdoptedCount: adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.Adopted),
            SupersededAdoptionCount: adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.Superseded),
            ActiveSeasonsCount: filteredSeasons.Count(s => s.Status == CropSeasonStatus.Active),
            UpcomingMandatoryItemsCount: upcomingMandatoryCareItems.Count,
            OverdueMandatoryItemsCount: mandatoryItems.Count(m => m.IsOverdue),
            PendingExceptionsCount: deviations.Count(d => d.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview),
            ApprovedExceptionsCount: deviations.Count(d => d.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException),
            PhiWarningsCount: phiWarnings.Count,
            OverallMandatoryComplianceRatePercent: totals.Rate,
            DueMandatoryOccurrencesCount: totals.Due,
            VerifiedMandatoryOccurrencesCount: totals.Verified,
            ApprovedMandatoryOccurrenceExceptionsCount: totals.ApprovedExceptions,
            OccurrenceHistoryComplete: totals.HistoryComplete);

        var report = new ProtocolComplianceReportResponse(
            AsOfDate: asOfDate,
            LookaheadDays: lookaheadDays,
            VarietyId: varietyId,
            MemberOrchardId: memberOrchardId,
            SeasonStatus: seasonStatus,
            Overview: overview,
            Adoptions: adoptions,
            UpcomingMandatoryCareItems: upcomingMandatoryCareItems,
            Deviations: deviations,
            PhiWarnings: phiWarnings,
            OrchardSummaries: orchardSummaries,
            PeriodStart: periodStart,
            PeriodEnd: periodEnd,
            VarietyLifecycleId: varietyLifecycleId);

        return (report, occurrenceSnapshot);
    }

    public async Task<OrchardProtocolComplianceDetailResponse?> GetOrchardComplianceDetailAsync(
        Guid memberOrchardId,
        DateOnly asOfDate,
        DateOnly periodStart,
        DateOnly periodEnd,
        int lookaheadDays,
        CropSeasonStatus? seasonStatus,
        Guid? varietyId = null,
        Guid? varietyLifecycleId = null,
        CancellationToken cancellationToken = default)
    {
        var orchard = await _dbContext.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == memberOrchardId)
            .Select(o => new
            {
                o.Id,
                o.OrchardName,
                OwnerUserId = o.OwnerId ?? Guid.Empty,
                OwnerFullName = o.Owner != null ? o.Owner.FullName : string.Empty
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (orchard is null)
        {
            return null;
        }

        var lookaheadEndDate = asOfDate.AddDays(lookaheadDays);

        var (report, occurrenceSnapshot) = await BuildReportAsync(
            asOfDate,
            periodStart,
            periodEnd,
            lookaheadDays,
            varietyId: varietyId,
            memberOrchardId: memberOrchardId,
            seasonStatus: seasonStatus,
            varietyLifecycleId: varietyLifecycleId,
            cancellationToken: cancellationToken);

        var seasonsCount = await _dbContext.CropSeasons
            .AsNoTracking()
            .CountAsync(s => s.Zone != null
                          && s.Zone.MemberOrchardId == memberOrchardId
                          && (!varietyId.HasValue || s.VarietyId == varietyId.Value)
                          && (!varietyLifecycleId.HasValue || s.BaselineLifecycleId == varietyLifecycleId.Value)
                          && (!seasonStatus.HasValue || s.Status == seasonStatus.Value),
                cancellationToken);

        var allMandatoryItems = await _dbContext.ExpectedCares
            .AsNoTracking()
            .Where(e => e.EnforcementLevel == CareEnforcementLevel.Mandatory
                     && e.CropSeasonStage != null
                     && e.CropSeasonStage.CropSeason != null
                     && e.CropSeasonStage.CropSeason.Zone != null
                     && e.CropSeasonStage.CropSeason.Zone.MemberOrchardId == memberOrchardId
                     && (!varietyId.HasValue || e.CropSeasonStage.CropSeason.VarietyId == varietyId.Value)
                     && (!varietyLifecycleId.HasValue || e.CropSeasonStage.CropSeason.BaselineLifecycleId == varietyLifecycleId.Value)
                     && (!seasonStatus.HasValue || e.CropSeasonStage.CropSeason.Status == seasonStatus.Value)
                     && (e.ComplianceStatus == ExpectedCareComplianceStatus.Verified
                         || e.ComplianceStatus == ExpectedCareComplianceStatus.ExceptionApproved
                         || e.DueWindowEnd < asOfDate
                         || e.DueWindowStart <= lookaheadEndDate))
            .OrderBy(e => e.ExpectedDate)
            .ThenBy(e => e.Id)
            .Select(e => new UpcomingMandatoryCareItemResponse(
                e.Id,
                e.CropSeasonStage!.CropSeasonId,
                e.CropSeasonStage.CropSeason!.SeasonName,
                e.CropSeasonStageId,
                e.CropSeasonStage.StageName,
                orchard.Id,
                orchard.OrchardName,
                e.AssignedOwnerUserId ?? orchard.OwnerUserId,
                e.AssignedOwnerUser != null ? e.AssignedOwnerUser.FullName : orchard.OwnerFullName,
                e.CareActionId,
                e.CareAction != null ? e.CareAction.CareType : string.Empty,
                e.CareAction != null ? e.CareAction.VietGapCriterionCode : null,
                e.EnforcementLevel,
                e.ExpectedDate,
                e.DueWindowStart,
                e.DueWindowEnd,
                e.ComplianceStatus,
                e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                    && e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                    && e.DueWindowEnd < asOfDate))
            .ToListAsync(cancellationToken);

        var summary = report.OrchardSummaries.Count > 0
            ? report.OrchardSummaries[0]
            : BuildOrchardSummary(
                orchard.Id,
                orchard.OrchardName,
                orchard.OwnerUserId,
                orchard.OwnerFullName,
                report.Adoptions,
                seasonsCount,
                occurrenceSnapshot.ForOrchard(memberOrchardId),
                report.Deviations,
                report.PhiWarnings);

        return new OrchardProtocolComplianceDetailResponse(
            MemberOrchardId: orchard.Id,
            OrchardName: orchard.OrchardName,
            OwnerUserId: orchard.OwnerUserId,
            OwnerFullName: orchard.OwnerFullName,
            AsOfDate: asOfDate,
            LookaheadDays: lookaheadDays,
            Summary: summary,
            Adoptions: report.Adoptions,
            MandatoryCareItems: allMandatoryItems,
            Deviations: report.Deviations,
            PhiWarnings: report.PhiWarnings,
            PeriodStart: periodStart,
            PeriodEnd: periodEnd,
            DueMandatoryOccurrences: occurrenceSnapshot.Items.Select(x => x.Occurrence).ToList(),
            VarietyId: varietyId,
            VarietyLifecycleId: varietyLifecycleId);
    }

    private static OrchardProtocolComplianceSummaryResponse BuildOrchardSummary(
        Guid orchardId,
        string orchardName,
        Guid ownerUserId,
        string ownerFullName,
        IReadOnlyList<ProtocolAdoptionReportItemResponse> adoptions,
        int seasonsCount,
        MandatoryOccurrenceSnapshot occurrenceSnapshot,
        IReadOnlyList<ProtocolDeviationSummaryItemResponse> deviations,
        IReadOnlyList<PhiWarningReportItemResponse> phiWarnings)
    {
        var totals = occurrenceSnapshot.CalculateTotals();

        return new OrchardProtocolComplianceSummaryResponse(
            MemberOrchardId: orchardId,
            OrchardName: orchardName,
            OwnerUserId: ownerUserId,
            OwnerFullName: ownerFullName,
            PendingAcknowledgmentCount: adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment),
            AdoptedCount: adoptions.Count(a => a.AdoptionStatus == ProtocolAdoptionStatus.Adopted),
            SeasonsCount: seasonsCount,
            TotalMandatoryItemsCount: totals.Due,
            CompletedMandatoryItemsCount: totals.Verified,
            OverdueMandatoryItemsCount: totals.Overdue,
            ExceptionApprovedCount: totals.ApprovedExceptions,
            PendingExceptionsCount: deviations.Count(d => d.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview),
            PhiWarningsCount: phiWarnings.Count,
            ComplianceRatePercent: totals.Rate,
            OccurrenceHistoryComplete: totals.HistoryComplete);
    }

    private sealed record SeasonHeaderProjection(
        Guid CropSeasonId,
        CropSeasonStatus Status,
        Guid MemberOrchardId,
        string OrchardName,
        Guid OwnerUserId,
        string OwnerFullName);
}
