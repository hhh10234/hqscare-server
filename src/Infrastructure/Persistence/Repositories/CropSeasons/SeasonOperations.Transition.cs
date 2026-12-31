using System.Text.Json;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations
{
    private sealed record Preview(string Revision, decimal? Expenses, List<CareTask> Tasks, List<VarietyLifecycle> Targets,
        Dictionary<Guid, InventoryItem> Products);

    private async Task<Preview> PreviewAsync(CropSeason s, DateOnly day, CancellationToken ct)
    {
        var orchard = s.Zone!.MemberOrchardId;
        var scoped = await db.ProtocolOrchardScopes.AnyAsync(g => g.VarietyId == s.VarietyId
            && g.State != ProtocolOrchardScopeState.Proposed, ct);
        var current = scoped ? EffectiveProtocolQuery.ScopedCurrent(db, day, orchard)
            : EffectiveProtocolQuery.DeliveredTo(db.VarietyLifecycles.Where(p => p.IsCurrent), orchard);
        var targets = await current.Where(p => p.VarietyId == s.VarietyId && p.Id != s.BaselineLifecycleId
            && p.Status == ProtocolLifecycleStatus.Published && p.EffectiveDate <= day
            && (p.EffectiveTo == null || p.EffectiveTo >= day))
            .Include(p => p.Stages).ThenInclude(l => l.SeasonalStages).ThenInclude(v => v.CareActions)
            .OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct);
        var tasks = await db.Set<CareTask>().Where(t => t.CropSeasonId == s.Id)
            .Include(t => t.Resources).OrderBy(t => t.Id).ToListAsync(ct);
        var totals = await new CropSeasonFinancialCalculator(db).CalculateAsync(orchard, [s.Id], ct);
        var costs = await db.Set<OperationalExpense>().Where(o => !o.IsDeleted &&
            (o.RelatedCropSeasonId == s.Id || o.RelatedCareTask!.CropSeasonId == s.Id))
            .OrderBy(o => o.Id).Select(o => new { o.Id, o.RowVersion }).ToListAsync(ct);
        var productIds = targets.SelectMany(p => p.Stages).SelectMany(l => l.SeasonalStages)
            .SelectMany(st => st.CareActions).Concat(s.Stages.SelectMany(st => st.ExpectedCares)
                .Where(c => c.CareAction is not null).Select(c => c.CareAction!))
            .Where(a => a.DefaultInputProductId.HasValue).Select(a => a.DefaultInputProductId!.Value).Distinct().ToArray();
        var stock = await db.Set<InventoryItem>().AsNoTracking().Include(item => item.StockUnit)
            .Where(item => item.MemberOrchardId == orchard && item.Status == InventoryItemStatus.Active &&
                item.InputProductId.HasValue && productIds.Contains(item.InputProductId.Value))
            .OrderBy(item => item.Id).ToListAsync(ct);
        var products = stock.GroupBy(item => item.InputProductId!.Value).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single());
        var revision = JsonSerializer.SerializeToUtf8Bytes(new
        {
            s.Id, s.RowVersion, s.BaselineLifecycleId, s.Zone.MemberOrchard!.OwnerId, PlanId = s.CarePlan?.Id,
            Targets = targets.Select(p => new { p.Id, p.RowVersion }),
            Costs = costs,
            Inventory = stock.Select(item => new { item.Id, item.RowVersion, item.WeightedAverageCost }),
            Estimate = totals.GetValueOrDefault(s.Id)?.EstimatedOperationalCost,
            Resources = tasks.SelectMany(t => t.Resources).OrderBy(r => r.Id).Select(r => new
                { r.Id, r.InventoryItemId, r.PlannedQuantity, r.ReservedQuantity, r.ActualQuantityUsed, r.CostBasisAtPosting }),
            Tasks = tasks.Select(t => new { t.Id, t.RowVersion }),
            Stages = s.Stages.OrderBy(t => t.Id).Select(t => new { t.Id, t.Status, t.ExpectedReviewDate,
                Cares = t.ExpectedCares.OrderBy(e => e.Id).Select(e => new { e.Id, e.RowVersion }) })
        });
        return new Preview(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(revision)),
            totals.GetValueOrDefault(s.Id)?.EstimatedOperationalCost, tasks, targets, products);
    }

    private async Task<string?> TransitionAsync(CropSeason s, OperationInput x, List<Entry> entries,
        Entry? parent, DateTimeOffset now, CancellationToken ct)
    {
        var today = now.ToVietnamDate();
        var state = await PreviewAsync(s, today, ct);
        var owner = s.Zone!.MemberOrchard!.OwnerId.GetValueOrDefault();
        var proposal = x.Kind switch
        {
            "propose" => x,
            "approve" when parent?.Kind == "propose" && parent.Row.RecordedBy == owner => parent.Input,
            "execute" when parent?.Kind == "approve" => entries.Find(e => e.Id == parent.Input.ParentId
                && e.Kind == "propose" && e.Row.RecordedBy == owner)?.Input,
            _ => null
        };
        if (proposal is null || proposal.Revision != state.Revision || (x.Kind != "propose"
            && entries.Exists(e => e.Kind == x.Kind && e.Input.ParentId == x.ParentId)))
        {
            return null;
        }

        var target = state.Targets.Find(p => p.Id == proposal.SubjectId);
        var approver = x.Kind == "execute" ? parent!.Row.RecordedBy : actor.Id;
        if (target is null || owner == Guid.Empty || (x.Kind == "execute" &&
            !await Reviewers.AnyAsync(u => u.Id == approver, ct)))
        {
            return null;
        }

        var choices = proposal.Choices ?? [];
        var tasks = state.Tasks.ToDictionary(t => t.Id, t => t.Status);
        if (choices.Any(c => !tasks.ContainsKey(c.TaskId)) || choices.DistinctBy(c => c.TaskId).Count() != choices.Count)
        {
            return null;
        }

        var decisions = state.Tasks.Select(t =>
        {
            var choice = choices.FirstOrDefault(c => c.TaskId == t.Id);
            return new SeasonTransitionTask(t.Id, t.Status, choice?.TargetActionId, choice?.CancellationReason);
        }).ToList();
        var actions = target.Stages.SelectMany(l => l.SeasonalStages).SelectMany(v => v.CareActions).ToDictionary(a => a.Id);
        var snapshot = new SeasonTransitionSnapshot(s.Id, s.BaselineLifecycleId, target.Id, owner,
            s.Status, s.StartDate, s.EndDate, true, state.Revision);
        if (!SeasonTransitionPolicy.CanExecute(snapshot with { Revision = proposal.Revision }, snapshot,
            today, owner, approver, proposal.Reference, tasks, actions.Keys.ToHashSet(), decisions)
            || s.CarePlan?.Adjustments.Any(a => a.Status == CarePlanAdjustmentStatus.Pending) == true)
        {
            return null;
        }

        var ownerDates = proposal.Dates ?? [];
        if (ownerDates.DistinctBy(d => d.ActionId).Count() != ownerDates.Count ||
            ownerDates.Any(d => !actions.TryGetValue(d.ActionId, out var action) || action.Recurrence != CareActionRecurrence.OneTime ||
                d.DueDate < today || d.DueDate > s.EndDate))
        {
            return null;
        }
        var summary = $"{s.BaselineLifecycle?.ProtocolName} v{s.BaselineLifecycle?.Version} ({s.BaselineLifecycleId}) → {target.ProtocolName} v{target.Version} ({target.Id})";
        if (x.Kind != "execute")
        {
            return summary + " · " + string.Join(", ", ownerDates.Select(d => $"{actions[d.ActionId].CareType} {d.DueDate:yyyy-MM-dd}"))
                + " · " + string.Join(", ", decisions.Where(d => d.TargetActionId.HasValue
                || d.CancellationReason is not null).Select(d => $"{d.TaskId}: {d.CancellationReason ?? actions[d.TargetActionId!.Value].CareType}"));
        }

        var adoption = await db.Set<ProtocolAdoption>().SingleOrDefaultAsync(a => a.MemberOrchardId == s.Zone.MemberOrchardId
            && a.VarietyLifecycleId == target.Id && a.AdoptionStatus != ProtocolAdoptionStatus.Superseded, ct);
        if (adoption is null || adoption.MarkSeasonApplied(s.Id).IsFailure)
        {
            return null;
        }

        var mapping = new Dictionary<Guid, Guid>();
        foreach (var decision in decisions)
        {
            var task = state.Tasks.First(t => t.Id == decision.TaskId);
            if (decision.CancellationReason is string reason)
            {
                var ids = task.Resources.Select(r => r.InventoryItemId).Distinct().ToArray();
                var stock = await db.Set<InventoryItem>().Where(item => ids.Contains(item.Id)).ToListAsync(ct);
                if (task.CancelForProtocolChange(reason, now, stock).IsFailure)
                {
                    return null;
                }

                if (task.ExpectedCareId is Guid cancelled)
                {
                    s.Stages.SelectMany(stage => stage.ExpectedCares)
                        .FirstOrDefault(e => e.Id == cancelled && e.OccurrenceNumber == task.ExpectedCareOccurrenceNumber)
                        ?.RevertToPlanned();
                }
            }
            else if (decision.TargetActionId is Guid next && task.ExpectedCareId is Guid care)
            {
                if (mapping.TryGetValue(care, out var selected) && selected != next)
                {
                    return null;
                }
                mapping[care] = next;
            }
        }

        var previous = s.Stages.ToDictionary(stage => stage.Id);
        var existing = s.Stages.SelectMany(stage => stage.ExpectedCares).Select(care => care.Id).ToHashSet();
        var applied = s.CarePlan is not null;
        if (!s.ChangeProtocol(target, adoption, mapping, today, owner, ownerDates.ToDictionary(d => d.ActionId, d => d.DueDate)))
        {
            return null;
        }

        if (!applied)
        {
            db.Entry(s.CarePlan!).State = EntityState.Added;
        }
        foreach (var removed in previous.Values.Where(old => !s.Stages.Contains(old)))
        {
            db.Entry(removed).State = EntityState.Deleted;
        }
        foreach (var stage in s.Stages)
        {
            if (!previous.ContainsKey(stage.Id))
            {
                db.Entry(stage).State = EntityState.Added;
            }
            foreach (var added in stage.ExpectedCares.Where(c => !existing.Contains(c.Id)))
            {
                db.Entry(added).State = EntityState.Added;
            }
        }

        return summary;
    }
}
