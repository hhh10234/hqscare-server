using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class ProtocolComplianceQueries
{
    public Task<ProtocolDeviationSummaryItemResponse?> GetDeviationDetailAsync(
        Guid adjustmentId, CancellationToken cancellationToken = default) =>
        _dbContext.CarePlanAdjustments.AsNoTracking()
            .Where(a => a.Id == adjustmentId
                && (a.DeviationClassification == CarePlanDeviationClassification.MinorDeviation
                    || a.DeviationClassification == CarePlanDeviationClassification.MajorExceptionRequired)
                && a.SeasonalCarePlan != null && a.SeasonalCarePlan.CropSeason != null
                && a.SeasonalCarePlan.CropSeason.Zone != null
                && a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard != null)
            .Select(a => new ProtocolDeviationSummaryItemResponse(
                a.Id,
                a.SeasonalCarePlan!.CropSeasonId,
                a.SeasonalCarePlan.CropSeason!.SeasonName,
                a.SeasonalCarePlan.CropSeason.Zone!.MemberOrchardId,
                a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard!.OrchardName,
                a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard.Owner != null
                    ? a.SeasonalCarePlan.CropSeason.Zone.MemberOrchard.Owner!.FullName : string.Empty,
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
            .SingleOrDefaultAsync(cancellationToken);
}
