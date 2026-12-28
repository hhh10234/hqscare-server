namespace HQSCare.Domain.Services;

public sealed record LotMovement(Guid EventId, Guid SourceId, Guid DestinationId, decimal Kilograms);

public sealed record RecallPart(Guid DeliveryId, Guid NodeId, decimal Kilograms);

public sealed record RecallBalance(decimal DeliveredKg, decimal ReturnedKg)
{
    public decimal RemainingKg => DeliveredKg - ReturnedKg;
}

public sealed class LotTraceability
{
    private readonly Dictionary<Guid, decimal> _balances;
    private readonly Dictionary<Guid, Dictionary<Guid, decimal>> _portions = [];
    private readonly Dictionary<Guid, Guid?> _allocations = [];
    private readonly Dictionary<Guid, LotMovement> _events = [];
    private readonly Dictionary<Guid, HashSet<Guid>> _children = [];
    private readonly Dictionary<Guid, HashSet<Guid>> _parents = [];

    public LotTraceability(IReadOnlyDictionary<Guid, decimal> harvestedKg)
    {
        ArgumentNullException.ThrowIfNull(harvestedKg);
        _balances = new Dictionary<Guid, decimal>(harvestedKg);
        foreach (var (id, kg) in harvestedKg)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kg);
            _portions.Add(id, new Dictionary<Guid, decimal> { [id] = kg });
        }
    }

    public decimal? AvailableKg(Guid id) => _balances.TryGetValue(id, out var kg) ? kg : null;

    public IReadOnlySet<Guid> Sources(Guid id) => Traverse(_parents, id);

    public IReadOnlySet<Guid> AffectedLots(Guid id) => Traverse(_children, id);

    /// <summary>Sum each surviving portion once even if several paths reach the same lot.</summary>
    public Dictionary<Guid, decimal> AffectedQuantities(Guid id, IReadOnlySet<Guid> retired) =>
        AffectedParts(id, retired).GroupBy(p => p.DeliveryId).ToDictionary(g => g.Key, g => g.Sum(p => p.Kilograms));

    public IEnumerable<RecallPart> AffectedParts(Guid id, IReadOnlySet<Guid> retired)
    {
        foreach (var node in AffectedLots(id).Append(id).Where(node => !retired.Contains(node)))
        {
            if (_portions.TryGetValue(node, out var portions))
            {
                foreach (var (root, kg) in portions.Where(kv => kv.Value > 0))
                {
                    yield return new RecallPart(root, node, kg);
                }
            }
        }
    }

    public bool TryRecord(LotMovement movement, Guid? selectedOrigin = null)
    {
        ArgumentNullException.ThrowIfNull(movement);
        if (_events.TryGetValue(movement.EventId, out var prior))
        {
            return prior == movement && _allocations[movement.EventId] == selectedOrigin;
        }

        var (eventId, source, destination, kg) = movement;
        if (eventId == Guid.Empty || destination == Guid.Empty || source == destination
            || kg <= 0 || !_balances.TryGetValue(source, out var available) || kg > available
            || _children.ContainsKey(destination)
            || (_balances.ContainsKey(destination) && !_parents.ContainsKey(destination)))
        {
            return false;
        }

        var before = _balances.GetValueOrDefault(destination);
        if (decimal.MaxValue - before < kg)
        {
            return false;
        }

        var portions = _portions[source];
        var positive = portions.Where(p => p.Value > 0).ToArray();
        Dictionary<Guid, decimal> transfer;
        if (kg == available && selectedOrigin is null)
        {
            transfer = positive.ToDictionary();
        }
        else
        {
            var origin = selectedOrigin ?? (positive.Length == 1 ? positive[0].Key : Guid.Empty);
            if (portions.GetValueOrDefault(origin) < kg)
            {
                return false;
            }
            transfer = new Dictionary<Guid, decimal> { [origin] = kg };
        }

        if (!_portions.TryGetValue(destination, out var received))
        {
            received = [];
            _portions.Add(destination, received);
        }
        foreach (var (root, moved) in transfer)
        {
            portions[root] -= moved;
            received[root] = received.GetValueOrDefault(root) + moved;
        }
        _allocations.Add(eventId, selectedOrigin);
        _events.Add(eventId, movement);
        _balances[source] -= kg;
        _balances[destination] = before + kg;
        Link(_children, source, destination);
        Link(_parents, destination, source);
        return true;
    }

    public static bool CanCloseRecall(Guid recallId, IReadOnlyCollection<RecallBalance> deliveries, Guid handlerId,
        Guid assignedVerifierId, IndependentReview? review) =>
        deliveries.Count > 0 && deliveries.All(d => d.DeliveredKg > 0 && d.RemainingKg == 0)
        && review is not null && review.AssignedVerifierId == assignedVerifierId && review.IsValidFor(recallId, handlerId);

    private static void Link(Dictionary<Guid, HashSet<Guid>> graph, Guid from, Guid to)
    {
        if (!graph.TryGetValue(from, out var links))
        {
            links = [];
            graph.Add(from, links);
        }

        links.Add(to);
    }

    private static HashSet<Guid> Traverse(Dictionary<Guid, HashSet<Guid>> graph, Guid start)
    {
        var seen = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var current))
        {
            if (!graph.TryGetValue(current, out var links))
            {
                continue;
            }

            foreach (var next in links.Where(seen.Add))
            {
                queue.Enqueue(next);
            }
        }

        return seen;
    }
}
