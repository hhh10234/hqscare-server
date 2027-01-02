using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class RecordDetailQueries
{
    private async Task<SafeRecordDetailResponse?> GetProtocolDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        var protocol = await context.VarietyLifecycles.AsNoTracking()
            .Where(p => p.Id == recordId && (isHtx
                || (p.Status == ProtocolLifecycleStatus.Published
                    && ((p.ScopeType == ProtocolScopeType.AllVarietyOrchards
                        && context.Plants.Any(plant => plant.VarietyId == p.VarietyId
                            && plant.LifecycleStatus == PlantLifecycleStatus.Active
                            && plant.PlantPosition!.PlantingRow!.Zone!.MemberOrchard!.OwnerId == userId
                            && plant.PlantPosition.PlantingRow.Zone.MemberOrchard.Status == OrchardStatus.Active))
                        || (p.ScopeType == ProtocolScopeType.DesignatedOrchards
                            && p.Adoptions.Any(a => a.MemberOrchard!.OwnerId == userId))))))
            .Select(p => new SafeProtocolDetailResponse(p.Id, p.VarietyId, p.ProtocolCode,
                p.ProtocolName, p.Version, p.Status.ToString(), p.EffectiveDate, p.StandardCode,
                p.StandardVersion, p.TechnicalReference, p.ChangeSummary))
            .SingleOrDefaultAsync(ct);

        return protocol is null ? null : new SafeRecordDetailResponse(
            RecordTypeWhitelist.VarietyLifecycle, protocol.Id, protocol.ProtocolName,
            protocol.Status, VarietyLifecycle: protocol);
    }

    private async Task<SafeRecordDetailResponse?> GetProtocolExceptionDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        var exception = await context.CarePlanAdjustments.AsNoTracking()
            .Where(a => a.Id == recordId
                && a.DeviationClassification == CarePlanDeviationClassification.MajorExceptionRequired
                && a.SeasonalCarePlan != null && a.SeasonalCarePlan.CropSeason != null
                && (isHtx || a.SeasonalCarePlan.CropSeason.Zone!.MemberOrchard!.OwnerId == userId))
            .Select(a => new SafeProtocolExceptionDetailResponse(a.Id,
                a.SeasonalCarePlan!.CropSeasonId, a.SeasonalCarePlan.CropSeason!.SeasonName,
                a.SeasonalCarePlan.CropSeason.Zone!.MemberOrchardId,
                a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard!.OrchardName,
                a.CareActionId, a.CareAction != null ? a.CareAction.CareType : string.Empty,
                a.BaselineRuleSnapshot, a.OriginalRule, a.AdjustedRule, a.Reason, a.EffectiveDate,
                a.ApprovalStatus.ToString(), a.Status.ToString(), a.ReviewerCredentialRef,
                a.ReviewDecisionNote, a.ReviewedAt))
            .SingleOrDefaultAsync(ct);

        return exception is null ? null : new SafeRecordDetailResponse(
            RecordTypeWhitelist.ProtocolException, exception.Id, exception.CareType,
            exception.ApprovalStatus, ProtocolException: exception);
    }

    private async Task<SafeRecordDetailResponse?> GetProtocolCareObligationDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        var obligation = await context.ExpectedCares.AsNoTracking()
            .Where(e => e.Id == recordId && e.EnforcementLevel == CareEnforcementLevel.Mandatory
                && e.CropSeasonStage != null && e.CropSeasonStage.CropSeason != null
                && (isHtx || e.CropSeasonStage.CropSeason.Zone!.MemberOrchard!.OwnerId == userId))
            .Select(e => new SafeProtocolCareObligationDetailResponse(e.Id,
                e.CropSeasonStage!.CropSeasonId, e.CropSeasonStage.CropSeason!.SeasonName,
                e.CropSeasonStage.CropSeason.Zone!.MemberOrchardId,
                e.CropSeasonStage.CropSeason.Zone.MemberOrchard!.OrchardName,
                e.CropSeasonStage.CropSeason.BaselineLifecycleId,
                e.CareAction != null ? e.CareAction.CareType : string.Empty,
                e.CareAction != null ? e.CareAction.VietGapCriterionCode : null,
                e.CropSeasonStage.StageName, e.EnforcementLevel.ToString(),
                e.DueWindowStart, e.DueWindowEnd, e.ComplianceStatus.ToString(), e.OccurrenceNumber))
            .SingleOrDefaultAsync(ct);

        return obligation is null ? null : new SafeRecordDetailResponse(
            RecordTypeWhitelist.ProtocolCareObligation, obligation.Id, obligation.CareType,
            obligation.ComplianceStatus, ProtocolCareObligation: obligation);
    }
}
