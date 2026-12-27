using System.Text.Json;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations
{
    private sealed record AlertScope(Guid Orchard, Guid Variety, Guid? Product, Guid? Lot, Dictionary<Guid, string>? Delivered = null);

    // A field application may have its own evidence document without a warehouse issue.
    private static IQueryable<Guid> ExposedSeasons(ApplicationDbContext context, Guid product)
    {
        var tasks = from resource in context.Set<TaskResource>()
                    join stock in context.Set<InventoryItem>() on resource.InventoryItemId equals stock.Id
                    join task in context.Set<CareTask>() on resource.CareTaskId equals task.Id
                    where stock.InputProductId == product && task.CropSeasonId.HasValue
                    select task.CropSeasonId;
        var applications = context.Set<PhiEvidenceDocument>().Where(d => d.InputProductId == product
            && d.Kind == PhiEvidenceKind.Application && d.CurrentStatus != PhiEvidenceStatus.Rejected)
            .Select(d => d.CropSeasonId);
        return context.CropSeasons.Where(s => tasks.Contains(s.Id) || applications.Contains(s.Id))
            .Select(s => s.Id);
    }

    internal static async Task<HashSet<Guid>> HeldAsync(ApplicationDbContext context, Guid[] ids, CancellationToken ct)
    {
        var result = new HashSet<Guid>();
        var rows = await context.Set<SeasonOperation>().AsNoTracking().Where(e =>
            e.Kind == "alert" || e.Kind == "release" || e.Kind == "finding" || e.Kind == "verify" || e.Kind == "reopen")
            .OrderBy(e => e.Sequence).ToListAsync(ct);
        if (rows.Count == 0)
        {
            return result;
        }

        var events = rows.ConvertAll(Entry.Parse);
        var seasons = await context.CropSeasons.Where(s => ids.Contains(s.Id))
            .Select(s => new { s.Id, s.VarietyId, Orchard = s.Zone!.MemberOrchardId }).ToListAsync(ct);
        foreach (var e in events.Where(e => e.Kind == "alert" || (e.Kind == "finding" && e.Input.Required)))
        {
            if (!Open(e, events))
            {
                continue;
            }

            if (e.Kind == "finding")
            {
                result.UnionWith(seasons.Where(s => s.Orchard == e.Input.SubjectId).Select(s => s.Id));
                continue;
            }

            if (e.Input.Scope == "lot")
            {
                continue;
            }
            if (e.Input.Scope == "season")
            {
                if (ids.Contains(e.Row.CropSeasonId))
                {
                    result.Add(e.Row.CropSeasonId);
                }
                continue;
            }

            var scope = JsonSerializer.Deserialize<AlertScope>(e.Row.Snapshot)!;
            if (e.Input.Scope == "product" && scope.Product is Guid product)
            {
                result.UnionWith(await ExposedSeasons(context, product).Where(id => ids.Contains(id)).ToListAsync(ct));
                continue;
            }

            result.UnionWith(seasons.Where(s => e.Input.Scope == "orchard"
                ? s.Orchard == scope.Orchard : s.VarietyId == scope.Variety).Select(s => s.Id));
        }

        return result;
    }

    // An application can be documented after the alert. Keep the original investigation set
    // and re-evaluate current exposure before accepting either a finding or a release.
    private async Task<Dictionary<Guid, string>?> InvestigationsAsync(Entry alert, List<Entry> events,
        CancellationToken ct, Network? network = null)
    {
        var scope = AlertDetails(alert, events);
        var delivered = scope.Delivered;
        if (delivered is null || scope.Product is not Guid product)
        {
            return delivered;
        }

        var exposed = ExposedSeasons(db, product);
        var lots = await db.DeliveryLots.Where(l => l.Status != DeliveryLotStatus.Cancelled &&
            exposed.Contains(l.CropSeasonId)).Select(l => new { l.Id, l.LotCode }).ToListAsync(ct);
        var added = lots.Where(l => delivered.TryAdd(l.Id, l.LotCode)).Select(l => l.Id).ToArray();
        if (added.Length > 0)
        {
            network ??= await NetworkAsync(db, ct, added);
            foreach (var root in added.SelectMany(id => network.Exposed(id)))
            {
                delivered.TryAdd(root, network.Lots[root].Code);
            }
        }
        return delivered;
    }

    private async Task<string?> TraceAsync(CropSeason s, OperationInput x, List<Entry> entries, Entry? parent,
        DateTimeOffset now, CancellationToken ct)
    {
        if (x.Kind == "release")
        {
            if (parent?.Kind != "alert" || !Open(parent, entries) ||
                !Review(parent, x, now).IsValidFor(parent.Id, parent.Row.RecordedBy))
            {
                return null;
            }
            var delivered = await InvestigationsAsync(parent, entries, ct);
            return delivered is not null && delivered.Keys.All(id => entries.Exists(e => e.Kind == "investigate"
                && e.Input.ParentId == parent.Id && e.Input.SubjectId == id && e.Row.RecordedBy != actor.Id))
                ? x.Reference : null;
        }

        if (x.Kind == "investigate")
        {
            return parent?.Kind == "alert" && Open(parent, entries) && parent.Input.AssignedVerifierId != actor.Id &&
                x.SubjectId is Guid lot && !string.IsNullOrWhiteSpace(x.Detail) &&
                (await InvestigationsAsync(parent, entries, ct))?.ContainsKey(lot) == true ? x.Detail : null;
        }

        if (x.Kind == "reconcile")
        {
            if (parent?.Kind != "alert" || !Open(parent, entries) || parent.Input.AssignedVerifierId == actor.Id ||
                AlertDetails(parent, entries).Delivered is not null)
            {
                return null;
            }
            var original = AlertDetails(parent, entries);
            if (original.Orchard != s.Zone!.MemberOrchardId || original.Variety != s.VarietyId)
            {
                return null;
            }
            // Reconstruct from the original scope without overwriting the alert or assuming zero deliveries.
            x = parent.Input;
        }
        if (x.Kind == "alert")
        {
            if (!x.AssignedVerifierId.HasValue || x.Scope is not ("season" or "orchard" or "variety" or "product" or "lot")
                || (x.Scope == "product" && !await db.Set<InputProduct>().AnyAsync(p => p.Id == x.SubjectId, ct)))
            {
                return null;
            }
            var seasons = db.CropSeasons.AsNoTracking();
            var exposed = ExposedSeasons(db, x.SubjectId.GetValueOrDefault());
            var scope = x.Scope switch
            {
                "product" => seasons.Where(a => exposed.Contains(a.Id)),
                "variety" => seasons.Where(a => a.VarietyId == s.VarietyId),
                "orchard" => seasons.Where(a => a.Zone!.MemberOrchardId == s.Zone!.MemberOrchardId),
                _ => seasons.Where(a => a.Id == s.Id)
            };
            var delivered = await db.DeliveryLots.Where(l => l.Status != DeliveryLotStatus.Cancelled &&
                scope.Select(a => a.Id).Contains(l.CropSeasonId) && (x.Scope != "lot" || x.SubjectId == l.Id))
                .ToDictionaryAsync(l => l.Id, l => l.LotCode, ct);
            if (x.Scope == "lot" && delivered.Count == 0)
            {
                return null;
            }
            var initial = await NetworkAsync(db, ct, delivered.Keys.ToArray());
            foreach (var root in delivered.Keys.ToArray().SelectMany(id => initial.Exposed(id)))
            {
                delivered.TryAdd(root, initial.Lots[root].Code);
            }

            return JsonSerializer.Serialize(new AlertScope(s.Zone!.MemberOrchardId, s.VarietyId,
                x.Scope == "product" ? x.SubjectId : null, x.Scope == "lot" ? x.SubjectId : null, delivered));
        }

        if (x.Kind is "move" or "recall")
        {
            var net = await NetworkAsync(db, ct, [x.SubjectId.GetValueOrDefault()]);
            if (x.SubjectId is not Guid source || net.Retired.Contains(source) || net.Blocked.Contains(source) && x.Kind == "move")
            {
                return null;
            }

            var graph = net.Graph;
            var roots = net.Roots(source);
            if (roots.Count == 0 || (x.DestinationId.HasValue && graph.AvailableKg(x.DestinationId.Value) is null))
            {
                return null;
            }
            if (x.Kind == "move" && x.DestinationId is Guid destination)
            {
                if (net.Retired.Contains(destination) || net.Blocked.Contains(destination))
                {
                    return null;
                }
                roots.UnionWith(net.Roots(destination));
            }
            var ids = roots.Select(r => net.Lots[r].Season).Distinct().ToArray();
            if (!ids.Contains(s.Id))
            {
                return null;
            }

            if (x.Kind == "move")
            {
                // Check both sides of a merge, including all ancestors even for a selected portion.
                var status = await SourceSafetyAsync(net, roots, ct);
                if (TraceStatus(net, source, roots, status) != PhiAssessmentStatus.Compliant)
                {
                    return null;
                }

                var to = x.DestinationId ?? x.RequestId;
                if (x.Kilograms is not decimal kg || decimal.Round(kg, 4) != kg ||
                    (!x.DestinationId.HasValue && await db.DeliveryLots.AnyAsync(l => l.Id == to, ct)) ||
                    roots.Overlaps(net.Blocked)
                    || !graph.TryRecord(new LotMovement(x.RequestId, source, to, kg), x.SourceId))
                {
                    return null;
                }
                return $"{to} · {graph.AvailableKg(to)} kg";
            }

            var parts = net.Parts(source);
            var snapshot = Totals(parts);
            if (!x.AssignedVerifierId.HasValue || snapshot.Count == 0 || net.Incomplete.Contains(source) ||
                parts.Any(p => net.Incomplete.Contains(p.NodeId)) ||
                net.Events.Where(e => e.Kind == "recall" && Open(e, net.Events)).Any(e =>
                    RecallTotals(e.Row.Snapshot).Keys.Any(snapshot.ContainsKey)))
            {
                return null;
            }
            // Preserve single-portion receipts. Splits keep their node identity, not a second buyer.
            return parts.Length == snapshot.Count ? JsonSerializer.Serialize(snapshot)
                : JsonSerializer.Serialize(new BranchSnapshot(parts));
        }

        if (parent?.Kind != "recall" || !Open(parent, entries))
        {
            return null;
        }

        var deliveries = RecallTotals(parent.Row.Snapshot);
        var currentNetwork = await NetworkAsync(db, ct, deliveries.Keys.Append(parent.Input.SubjectId!.Value).ToArray());
        var currentParts = currentNetwork.Parts(parent.Input.SubjectId.Value);
        var current = Totals(currentParts);
        var branches = Branches(parent.Row.Snapshot);
        // An old aggregate cannot establish which branch was returned. Leave it on hold for reconciliation.
        if (current.Count != deliveries.Count || currentNetwork.Incomplete.Contains(parent.Input.SubjectId.Value)
            || currentParts.Any(p => currentNetwork.Incomplete.Contains(p.NodeId))
            || (branches is null ? currentParts.Length != current.Count : !currentParts.SequenceEqual(branches))
            || deliveries.Any(pair => !currentNetwork.Lots.TryGetValue(pair.Key, out var lot)
                || pair.Value > lot.Kg || current.GetValueOrDefault(pair.Key) != pair.Value))
        {
            return null;
        }

        var remaining = branches?.ToDictionary(p => (p.DeliveryId, p.NodeId), p => p.Kilograms);
        bool Allocate(OperationInput input)
        {
            if (remaining is null)
            {
                return input.DestinationId is null;
            }
            if (input.SubjectId is not Guid root || input.DestinationId is not Guid node ||
                input.Kilograms is not decimal weight || weight <= 0 ||
                !remaining.TryGetValue((root, node), out var available) || weight > available)
            {
                return false;
            }
            remaining[(root, node)] = available - weight;
            return true;
        }

        var ledger = new RecallLedger(parent.Id, parent.Row.RecordedBy, parent.Input.AssignedVerifierId!.Value, deliveries);
        var actions = entries.Where(e => e.Input.ParentId == parent.Id && e.Kind is "contact" or "receive").ToList();
        foreach (var action in actions)
        {
            var item = action.Input;
            if (action.Kind == "contact")
            {
                if (!ledger.TryRecordContact(new RecallContact(action.Id, item.SubjectId!.Value, item.Reference)))
                {
                    return null;
                }
            }
            else if (!Allocate(item) || !ledger.TryReceive(new RecallReceipt(action.Id, item.SubjectId!.Value, item.Kilograms!.Value, item.Reference)))
            {
                return null;
            }
        }

        if (x.Kind == "close")
        {
            return (remaining is null || remaining.Values.All(kg => kg == 0))
                && deliveries.Keys.All(id => actions.Exists(e => e.Kind == "contact" && e.Input.SubjectId == id))
                && ledger.TryClose(Review(parent, x, now)) ? x.Reference : null;
        }

        if (parent.Row.RecordedBy != actor.Id || x.SubjectId is not Guid delivery)
        {
            return null;
        }

        if (x.Kind == "contact")
        {
            return !x.DestinationId.HasValue && ledger.TryRecordContact(new RecallContact(x.RequestId, delivery, x.Reference)) ? x.Reference : null;
        }

        return x.Kilograms is decimal returned && decimal.Round(returned, 4) == returned && Allocate(x) && ledger.TryReceive(new RecallReceipt(x.RequestId, delivery, returned, x.Reference))
            ? $"{(remaining is null ? ledger.Balance(delivery)?.RemainingKg : remaining[(delivery, x.DestinationId!.Value)])} kg" : null;
    }

    private sealed record BranchSnapshot(RecallPart[] Parts);

    private static RecallPart[]? Branches(string snapshot) =>
        JsonSerializer.Deserialize<BranchSnapshot>(snapshot)?.Parts;

    private static Dictionary<Guid, decimal> Totals(RecallPart[] parts) =>
        parts.GroupBy(p => p.DeliveryId).ToDictionary(g => g.Key, g => g.Sum(p => p.Kilograms));

    private static Dictionary<Guid, decimal> RecallTotals(string snapshot) =>
        Branches(snapshot) is { } parts ? Totals(parts) : JsonSerializer.Deserialize<Dictionary<Guid, decimal>>(snapshot)!;
}
