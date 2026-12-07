namespace HQSCare.Application.Features.OutputContracts;

public interface IOutputContractCompletionReads
{
    // Reads QC-accepted totals per contract item and whether any delivery lot still awaits inspection, under the contract lock.
    Task<OutputContractCompletionState> GetStateAsync(Guid contractId, CancellationToken ct);
}

// HasDeliveryLots counts every lot of the contract except cancelled ones (GBR-121); it decides whether the contract can be cancelled.
public sealed record OutputContractCompletionState(IReadOnlyDictionary<Guid, decimal> AcceptedByItem, bool HasPendingLots,
    bool HasDeliveryLots = false);
