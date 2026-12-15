namespace HQSCare.Infrastructure.Storage;

public sealed record ContractFileInventoryPage(IReadOnlyList<string> ObjectKeys, string? ContinuationToken);

public interface IContractFileInventory
{
    Task<ContractFileInventoryPage> ReadOwnedPageAsync(string? continuationToken, CancellationToken ct);
}
