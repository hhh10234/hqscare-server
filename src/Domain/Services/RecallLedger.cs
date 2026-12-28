namespace HQSCare.Domain.Services;

public sealed record RecallReceipt(Guid EventId, Guid DeliveryId, decimal Kilograms, string Reference);

public sealed record RecallContact(Guid EventId, Guid DeliveryId, string Reference);

public sealed class RecallLedger
{
    private readonly Dictionary<Guid, RecallBalance> _balances = [];
    private readonly Dictionary<Guid, RecallReceipt> _receipts = [];
    private readonly Dictionary<Guid, RecallContact> _contacts = [];
    private readonly Guid _recallId;
    private readonly Guid _handlerId;
    private readonly Guid _verifierId;

    public RecallLedger(Guid recallId, Guid handlerId, Guid verifierId, IReadOnlyDictionary<Guid, decimal> deliveries)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        ArgumentOutOfRangeException.ThrowIfEqual(recallId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(handlerId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(verifierId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(verifierId, handlerId);
        _recallId = recallId;
        _handlerId = handlerId;
        _verifierId = verifierId;
        foreach (var (id, kg) in deliveries)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kg);
            _balances.Add(id, new RecallBalance(kg, 0m));
        }
    }

    public IndependentReview? Closure { get; private set; }

    public RecallBalance? Balance(Guid deliveryId) => _balances.GetValueOrDefault(deliveryId);

    public bool TryRecordContact(RecallContact contact)
    {
        ArgumentNullException.ThrowIfNull(contact);
        if (_contacts.TryGetValue(contact.EventId, out var prior))
        {
            return prior == contact;
        }

        return Closure is null && contact.EventId != Guid.Empty && !_receipts.ContainsKey(contact.EventId)
            && _balances.ContainsKey(contact.DeliveryId) && !string.IsNullOrWhiteSpace(contact.Reference)
            && _contacts.TryAdd(contact.EventId, contact);
    }

    public bool TryReceive(RecallReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        if (_receipts.TryGetValue(receipt.EventId, out var prior))
        {
            return prior == receipt;
        }

        if (Closure is not null || receipt.EventId == Guid.Empty || _contacts.ContainsKey(receipt.EventId)
            || !_balances.TryGetValue(receipt.DeliveryId, out var balance)
            || string.IsNullOrWhiteSpace(receipt.Reference)
            || receipt.Kilograms <= 0 || receipt.Kilograms > balance.RemainingKg)
        {
            return false;
        }

        _receipts.Add(receipt.EventId, receipt);
        _balances[receipt.DeliveryId] = balance with { ReturnedKg = balance.ReturnedKg + receipt.Kilograms };
        return true;
    }

    public bool TryClose(IndependentReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (Closure is not null)
        {
            return Closure == review;
        }

        if (!LotTraceability.CanCloseRecall(_recallId, _balances.Values, _handlerId, _verifierId, review))
        {
            return false;
        }

        Closure = review;
        return true;
    }
}
