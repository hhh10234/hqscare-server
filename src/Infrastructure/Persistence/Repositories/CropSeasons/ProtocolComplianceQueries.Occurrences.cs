using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class ProtocolComplianceQueries
{
    private async Task<MandatoryOccurrenceSnapshot> ReadMandatoryOccurrencesAsync(
        List<Guid> seasonIds,
        DateOnly asOfDate,
        DateOnly periodStart,
        DateOnly periodEnd,
        CancellationToken cancellationToken)
    {
        var through = periodEnd < asOfDate ? periodEnd : asOfDate;
        if (seasonIds.Count == 0 || periodStart > through)
        {
            return new([], [], asOfDate);
        }

        var cares = await _dbContext.ExpectedCares
            .AsNoTracking()
            .Where(care => care.EnforcementLevel == CareEnforcementLevel.Mandatory
                && care.CropSeasonStage != null
                && seasonIds.Contains(care.CropSeasonStage.CropSeasonId)
                && (care.DueWindowEnd >= periodStart && care.DueWindowEnd <= through
                    || care.VerifiedOccurrences.Any(o => o.DueDate >= periodStart && o.DueDate <= through)
                    || !care.HasFullOccurrenceHistory
                        && (care.CropSeasonStage.StartDate ?? care.CropSeasonStage.CropSeason!.StartDate) <= through))
            .Select(care => new OccurrenceScheduleProjection(
                care.Id,
                care.CareActionId,
                care.CropSeasonStageId,
                care.CropSeasonStage!.CropSeasonId,
                care.CropSeasonStage.CropSeason!.Zone!.MemberOrchardId,
                care.CropSeasonStage.StartDate ?? care.CropSeasonStage.CropSeason!.StartDate,
                care.CareAction!.Recurrence,
                care.CareAction!.AllowedToleranceDays,
                care.HasFullOccurrenceHistory || (care.CareAction!.Recurrence == CareActionRecurrence.OneTime
                    && !_dbContext.CarePlanAdjustments.Any(a => a.CareActionId == care.CareActionId
                        && a.TargetCropSeasonStageId == care.CropSeasonStageId
                        && a.NewOneTimeDate != null
                        && a.Status == CarePlanAdjustmentStatus.Applied)),
                care.VerifiedOccurrences.Where(o => o.OccurrenceNumber == 0)
                    .Select(o => (DateOnly?)o.DueDate).FirstOrDefault(),
                new OccurrenceProjection(care.OccurrenceNumber, care.ExpectedDate, care.DueWindowEnd,
                    care.ComplianceStatus, care.VerifiedCareTaskId),
                care.VerifiedOccurrences.Where(o => o.DueDate >= periodStart && o.DueDate <= through)
                    .Select(o => new OccurrenceProjection(o.OccurrenceNumber, o.ExpectedDate, o.DueDate,
                        ExpectedCareComplianceStatus.Verified, o.VerifiedCareTaskId))
                    .ToList()))
            .ToListAsync(cancellationToken);

        var due = new List<(OccurrenceScheduleProjection Schedule, OccurrenceProjection Occurrence)>();
        var incompleteOrchards = new HashSet<Guid>();
        foreach (var schedule in cares)
        {
            var firstKnownDueDate = schedule.FirstLegacyDueDate ?? schedule.Current.DueDate;
            var earliestPossibleDue = schedule.Recurrence == CareActionRecurrence.Recurring
                ? schedule.StageStart.AddDays(schedule.AllowedToleranceDays)
                : schedule.StageStart;
            if (!schedule.HasFullHistory && earliestPossibleDue < firstKnownDueDate
                && periodStart < firstKnownDueDate && earliestPossibleDue <= through)
            {
                incompleteOrchards.Add(schedule.OrchardId);
            }

            due.AddRange(schedule.Prior.Select(o => (schedule, o)));
            if (schedule.Current.DueDate >= periodStart && schedule.Current.DueDate <= through)
            {
                due.Add((schedule, schedule.Current));
            }
        }

        var verifiedTaskIds = due.Where(x => x.Occurrence.VerifiedCareTaskId.HasValue)
            .Select(x => x.Occurrence.VerifiedCareTaskId!.Value).Distinct().ToList();
        var legacyVerifiedCareIds = due.Where(x => x.Occurrence is
            { Number: 0, Status: ExpectedCareComplianceStatus.Verified, VerifiedCareTaskId: null })
            .Select(x => x.Schedule.ExpectedCareId).Distinct().ToList();

        var verifications = await _dbContext.CareTasks
            .AsNoTracking()
            .Where(t => t.Status == CareTaskStatus.Verified
                && t.VerifiedAt != null
                && t.ExpectedCareId != null
                && (verifiedTaskIds.Contains(t.Id) || (t.ExpectedCareOccurrenceNumber == null
                    && legacyVerifiedCareIds.Contains(t.ExpectedCareId.Value))))
            .Select(t => new OccurrenceVerification(
                t.Id,
                t.ExpectedCareId!.Value,
                t.CropSeasonId,
                t.CropSeasonStageId,
                t.MemberOrchardId,
                t.VerifiedAt!.Value,
                t.ExpectedCareOccurrenceNumber == null && _dbContext.CarePlanAdjustments.Any(a =>
                    a.TargetCropSeasonStageId == t.CropSeasonStageId
                    && a.CareActionId == t.ExpectedCare!.CareActionId
                    && (a.NewOneTimeDate != null || a.NewCycleIntervalDays != null)
                    && a.Status == CarePlanAdjustmentStatus.Applied
                    && (a.AppliedAt == null || a.AppliedAt > t.VerifiedAt))))
            .ToListAsync(cancellationToken);

        var verificationsByCare = verifications.ToLookup(v => v.ExpectedCareId);
        var items = new List<OrchardOccurrence>(due.Count);
        foreach (var (schedule, occurrence) in due)
        {
            OccurrenceVerification? verifiedBy = null;
            if (occurrence.Status == ExpectedCareComplianceStatus.Verified)
            {
                var matches = verificationsByCare[schedule.ExpectedCareId]
                    .Where(v => v.OrchardId == schedule.OrchardId
                        && v.CropSeasonId == schedule.CropSeasonId
                        && v.StageId == schedule.StageId
                        && (occurrence.VerifiedCareTaskId is { } taskId ? v.TaskId == taskId : !v.LegacyScheduleChanged))
                    .Take(2)
                    .ToList();
                if (matches.Count == 1)
                {
                    verifiedBy = matches[0];
                }
                else
                {
                    incompleteOrchards.Add(schedule.OrchardId);
                }
            }

            items.Add(new OrchardOccurrence(schedule.OrchardId, new MandatoryCareOccurrenceResponse(
                schedule.ExpectedCareId, occurrence.Number, schedule.CropSeasonId, schedule.StageId,
                schedule.CareActionId, occurrence.ExpectedDate, occurrence.DueDate, occurrence.Status,
                verifiedBy?.TaskId, verifiedBy?.VerifiedAt)));
        }

        return new(items.OrderBy(x => x.Occurrence.DueDate)
            .ThenBy(x => x.Occurrence.ExpectedCareId)
            .ThenBy(x => x.Occurrence.OccurrenceNumber)
            .ToList(), incompleteOrchards, asOfDate);
    }

    private sealed record OccurrenceScheduleProjection(
        Guid ExpectedCareId,
        Guid CareActionId,
        Guid StageId,
        Guid CropSeasonId,
        Guid OrchardId,
        DateOnly StageStart,
        CareActionRecurrence Recurrence,
        int AllowedToleranceDays,
        bool HasFullHistory,
        DateOnly? FirstLegacyDueDate,
        OccurrenceProjection Current,
        List<OccurrenceProjection> Prior);

    private sealed record OccurrenceProjection(
        int Number, DateOnly ExpectedDate, DateOnly DueDate, ExpectedCareComplianceStatus Status, Guid? VerifiedCareTaskId);

    private sealed record OccurrenceVerification(
        Guid TaskId, Guid ExpectedCareId, Guid? CropSeasonId, Guid? StageId, Guid OrchardId,
        DateTimeOffset VerifiedAt, bool LegacyScheduleChanged);

    private sealed record OrchardOccurrence(Guid OrchardId, MandatoryCareOccurrenceResponse Occurrence);

    private sealed record OccurrenceTotals(int Due, int Verified, int ApprovedExceptions, int Overdue, bool HistoryComplete)
    {
        public decimal? Rate => !HistoryComplete ? null : Due == 0
            ? 100m : Math.Round(Verified * 100m / Due, 2, MidpointRounding.AwayFromZero);
    }

    private sealed record MandatoryOccurrenceSnapshot(
        IReadOnlyList<OrchardOccurrence> Items, HashSet<Guid> IncompleteOrchards, DateOnly AsOfDate)
    {
        public MandatoryOccurrenceSnapshot ForOrchard(Guid orchardId) => new(
            Items.Where(x => x.OrchardId == orchardId).ToList(),
            IncompleteOrchards.Contains(orchardId) ? [orchardId] : [],
            AsOfDate);

        public OccurrenceTotals CalculateTotals() => new(
            Items.Count,
            Items.Count(x => x.Occurrence.VerifiedCareTaskId.HasValue),
            Items.Count(x => x.Occurrence.ComplianceStatus == ExpectedCareComplianceStatus.ExceptionApproved),
            Items.Count(x => x.Occurrence.ComplianceStatus is not
                (ExpectedCareComplianceStatus.Verified or ExpectedCareComplianceStatus.ExceptionApproved)
                && x.Occurrence.DueDate < AsOfDate),
            IncompleteOrchards.Count == 0);
    }
}
