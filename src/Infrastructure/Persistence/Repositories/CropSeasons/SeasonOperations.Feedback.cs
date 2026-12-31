using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Common;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations
{
    private async Task<string?> FeedbackAsync(CropSeason season, OperationInput input, List<Entry> entries,
        Entry? parent, DateTimeOffset now, CancellationToken ct)
    {
        var orchard = season.Zone!.MemberOrchard!;
        if (season.Status != CropSeasonStatus.Active || orchard.Status != OrchardStatus.Active
            || orchard.OwnerId is not Guid owner || input.Revision != (await PreviewAsync(season, now.ToVietnamDate(), ct)).Revision)
        {
            return null;
        }

        var outcome = Convert.ToBase64String(season.RowVersion);
        switch (input.Kind)
        {
            case "receipt":
                if (season.CarePlan is null || entries.Any(e => e.Kind == "receipt" && e.Row.RecordedBy == owner
                    && e.Row.Snapshot == season.CarePlan.Id.ToString()))
                {
                    return null;
                }
                outcome = season.CarePlan.Id.ToString();
                break;
            case "feedback":
                if (input.Code is not ("rain" or "pest" or "supply" or "advance" or "finish" or "cancel" or "other")
                    || string.IsNullOrWhiteSpace(input.Detail))
                {
                    return null;
                }
                break;
            case "accept":
            case "decline":
                if (parent?.Kind != "feedback" || parent.Row.RecordedBy != owner || parent.Row.Snapshot != outcome
                    || entries.Any(e => e.Input.ParentId == parent.Id && e.Kind is "accept" or "decline"))
                {
                    return null;
                }
                // Technical operations retain their own evidence, close and harvest safety checks.
                break;
            case "reschedule":
                var stage = season.Stages.SingleOrDefault(s => s.Status == CropSeasonStageStatus.Active);
                var care = stage?.ExpectedCares.Where(c => c.CareActionId == input.SubjectId
                    && !c.VerifiedCareTaskId.HasValue && c.ComplianceStatus != ExpectedCareComplianceStatus.Verified)
                    .OrderBy(c => c.ExpectedDate).FirstOrDefault();
                if (stage is null || care?.CareAction is not { } action || care.VerifiedCareTaskId.HasValue
                    || care.ComplianceStatus == ExpectedCareComplianceStatus.Verified || string.IsNullOrWhiteSpace(input.Detail))
                {
                    return null;
                }
                var today = now.ToVietnamDate();
                var recurring = action.Recurrence == CareActionRecurrence.Recurring;
                if (recurring ? input.Amount is not (> 0 and <= 3650) || decimal.Truncate(input.Amount.Value) != input.Amount
                    : input.From is not DateOnly date || date < today || date == care.ExpectedDate)
                {
                    return null;
                }
                var proposed = recurring ? null : input.From;
                var cycle = recurring ? (int?)input.Amount : null;
                var basis = proposed is DateOnly day ? await new PhiScheduleEvidence(phi).ReadAsync(season, action, [day], ct) : null;
                var result = season.AdjustCarePlan(action.Id, $"{action.CareType} {care.ExpectedDate:yyyy-MM-dd}",
                    input.Detail, input.Reference, today, today, now, cycle, proposed, targetStageId: stage.Id,
                    baselineLifecycle: season.BaselineLifecycle, phiBasis: basis, requireReview: true);
                if (result.IsFailure)
                {
                    return null;
                }
                db.Entry(result.Value).State = EntityState.Added;
                db.Entry(season).Property(s => s.SeasonName).IsModified = true;
                outcome = result.Value.Id.ToString();
                break;
            default:
                return null;
        }

        List<Guid> recipients = Cooperative ? [owner] : await Reviewers.Select(u => u.Id).ToListAsync(ct);
        foreach (var recipient in recipients)
        {
            db.Notifications.Add(Notification.Create(recipient, "SeasonFeedback",
                $"{season.SeasonName} · {input.Kind} · {input.Reference}", now, RecordTypeWhitelist.CropSeason,
                season.Id, $"season-feedback:{input.RequestId}:{recipient}"));
        }
        return outcome;
    }
}
