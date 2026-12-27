using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;

namespace HQSCare.Domain.Entities;

public sealed partial class CropSeason
{
    /// <summary>Keep historical obligations intact. Replace only untouched future stages and preserve reviewed stages.</summary>
    public bool ChangeProtocol(VarietyLifecycle target, ProtocolAdoption adoption,
        IReadOnlyDictionary<Guid, Guid> mapping, DateOnly day, Guid owner, IReadOnlyDictionary<Guid, DateOnly> dates)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(adoption);
        ArgumentNullException.ThrowIfNull(mapping);
        if (Status != CropSeasonStatus.Active || day < StartDate || day > EndDate ||
            Zone?.MemberOrchard?.OwnerId != owner || target.VarietyId != VarietyId ||
            target.Status != ProtocolLifecycleStatus.Published || target.Id == BaselineLifecycleId ||
            adoption.VarietyLifecycleId != target.Id || adoption.MemberOrchardId != Zone.MemberOrchardId ||
            adoption.AdoptionStatus != ProtocolAdoptionStatus.Adopted)
        {
            return false;
        }

        var old = BaselineLifecycle?.Stages.FirstOrDefault(l => l.Id == CurrentLifecycleStageId);
        var next = target.Stages.FirstOrDefault(l => l.StageOrder == old?.StageOrder);
        var start = old?.SeasonalStages.FirstOrDefault(st => st.Id == InitialSeasonalStageId);
        var initial = next?.SeasonalStages.FirstOrDefault(st => st.StageOrder == start?.StageOrder);
        if (next is null || initial is null)
        {
            return false;
        }

        var stages = next.SeasonalStages.ToDictionary(st => st.StageOrder);
        if (CarePlan is not null)
        {
            var active = Stages.SingleOrDefault(st => st.Status == CropSeasonStageStatus.Active);
            if (active is null || !stages.TryGetValue(active.StageOrder, out var current))
            {
                return false;
            }

            // Never backdate a new stage or silently skip a newly introduced earlier obligation.
            if (stages.Keys.Any(order => order >= initial.StageOrder && order < active.StageOrder &&
                !Stages.Any(st => st.StageOrder == order && st.Status == CropSeasonStageStatus.Closed)))
            {
                return false;
            }

            foreach (var stage in Stages.Where(st => st.Status != CropSeasonStageStatus.Closed).ToArray())
            {
                if (!stages.TryGetValue(stage.StageOrder, out var replacement))
                {
                    if (stage.Status != CropSeasonStageStatus.NotStarted || stage.ExpectedCares.Count != 0 ||
                        stage.Reviews.Count != 0 || CarePlan.Adjustments.Any(a => a.TargetCropSeasonStageId == stage.Id))
                    {
                        return false;
                    }
                    _stages.Remove(stage);
                    continue;
                }

                if (!stage.TryChangeProtocol(replacement, mapping))
                {
                    return false;
                }
            }

            foreach (var added in stages.Values.Where(st => st.StageOrder > active.StageOrder &&
                !Stages.Any(existing => existing.StageOrder == st.StageOrder)))
            {
                var review = EndDate ?? CarePlanDates.AddDays(day, 30);
                if (!review.HasValue)
                {
                    return false;
                }
                _stages.Add(CropSeasonStage.Create(Id, added.Id, added.StageOrder, added.StageName, review.Value));
            }

            foreach (var action in current.CareActions.Where(a => !active.ExpectedCares.Any(e => e.CareActionId == a.Id)))
            {
                var due = day;
                if ((action.Recurrence == CareActionRecurrence.OneTime && !dates.TryGetValue(action.Id, out due))
                    || due < day || due > EndDate || !CarePlanDates.CanSetDueWindow(due, action.AllowedToleranceDays))
                {
                    return false;
                }
                active.AddExpectedCare(action.Id, due, action.EnforcementLevel, owner, action.AllowedToleranceDays);
            }
        }

        BaselineLifecycleId = target.Id;
        BaselineLifecycle = target;
        CurrentLifecycleStageId = next.Id;
        CurrentLifecycleStage = next;
        InitialSeasonalStageId = initial.Id;
        InitialSeasonalStage = initial;
        if (CarePlan is null)
        {
            return initial.CareActions.Where(a => a.Recurrence == CareActionRecurrence.OneTime)
                .All(a => dates.TryGetValue(a.Id, out var due) && due >= day)
                && ApplyCarePlan(target, day, dates, null, adoption.Id, owner).IsSuccess;
        }

        CarePlan.ChangeProtocol(target, adoption);
        return true;
    }
}
